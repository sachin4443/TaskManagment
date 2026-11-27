using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Contracts;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;
using TodoReport.Api.Infrastructure;
using TodoReport.Api.Services;

namespace TodoReport.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/teams")]
public class TeamsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    private readonly CurrentUser _current;

    public TeamsController(AppDbContext db, AuditService audit, CurrentUser current)
    {
        _db = db;
        _audit = audit;
        _current = current;
    }

    private async Task<List<TeamDto>> QueryTeams(IQueryable<Team> teams)
    {
        var now = DateTime.UtcNow;
        var list = await teams.AsNoTracking().OrderBy(t => t.Name).Select(t => new
        {
            t.Id, t.Name, t.Description, t.LeadId, LeadName = t.Lead != null ? t.Lead.Name : null, t.IsActive, t.CreatedAt,
            Members = t.Members.Count(m => m.Status == UserStatus.Active)
        }).ToListAsync();
        var ids = list.Select(t => t.Id).ToList();
        var stats = await _db.Tasks.AsNoTracking()
            .Where(t => !t.IsArchived && t.TeamId != null && ids.Contains(t.TeamId.Value))
            .GroupBy(t => t.TeamId)
            .Select(g => new
            {
                TeamId = g.Key,
                Open = g.Count(t => t.Status != TaskItemStatus.Completed && t.Status != TaskItemStatus.Cancelled),
                Completed = g.Count(t => t.Status == TaskItemStatus.Completed),
                Overdue = g.Count(t => t.Status != TaskItemStatus.Completed && t.Status != TaskItemStatus.Cancelled && t.DueDate < now)
            }).ToListAsync();
        return list.Select(t =>
        {
            var s = stats.FirstOrDefault(x => x.TeamId == t.Id);
            return new TeamDto(t.Id, t.Name, t.Description, t.LeadId, t.LeadName, t.IsActive, t.Members,
                s?.Open ?? 0, s?.Completed ?? 0, s?.Overdue ?? 0, t.CreatedAt);
        }).ToList();
    }

    /// <summary>Teams visible to the user: all with Teams.View, otherwise own team + led teams.</summary>
    [HttpGet]
    public async Task<List<TeamDto>> List([FromQuery] bool activeOnly = false)
    {
        var q = _db.Teams.AsQueryable();
        if (activeOnly) q = q.Where(t => t.IsActive);
        if (!await _current.HasAsync(AppModules.Teams, PermissionAction.View))
        {
            var me = await _current.GetRequiredAsync();
            q = q.Where(t => t.Id == me.TeamId || t.LeadId == me.Id);
        }
        return await QueryTeams(q);
    }

    /// <summary>Public list used by the registration form.</summary>
    [AllowAnonymous]
    [HttpGet("public")]
    public async Task<List<IdName>> PublicList() =>
        await _db.Teams.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.Name).Select(t => new IdName(t.Id, t.Name)).ToListAsync();

    [HttpGet("{id:int}")]
    public async Task<TeamDetailDto> Get(int id)
    {
        var me = await _current.GetRequiredAsync();
        var team = (await QueryTeams(_db.Teams.Where(t => t.Id == id))).FirstOrDefault() ?? throw AppException.NotFound("Team");
        if (!await _current.HasAsync(AppModules.Teams, PermissionAction.View) && team.LeadId != me.Id && me.TeamId != id)
            throw AppException.Forbidden();

        var now = DateTime.UtcNow;
        var members = await _db.Users.AsNoTracking().Where(u => u.TeamId == id).OrderBy(u => u.Name)
            .Select(u => new { u.Id, u.UserName, u.Name, u.Email, Role = u.IsRootAdmin ? "Root Admin" : u.Role.Name, u.Status })
            .ToListAsync();
        var memberIds = members.Select(m => m.Id).ToList();
        var stats = await _db.Tasks.AsNoTracking()
            .Where(t => !t.IsArchived && t.AssigneeId != null && memberIds.Contains(t.AssigneeId.Value))
            .GroupBy(t => t.AssigneeId)
            .Select(g => new
            {
                UserId = g.Key,
                Open = g.Count(t => t.Status != TaskItemStatus.Completed && t.Status != TaskItemStatus.Cancelled),
                Completed = g.Count(t => t.Status == TaskItemStatus.Completed),
                Overdue = g.Count(t => t.Status != TaskItemStatus.Completed && t.Status != TaskItemStatus.Cancelled && t.DueDate < now)
            }).ToListAsync();
        var memberDtos = members.Select(m =>
        {
            var s = stats.FirstOrDefault(x => x.UserId == m.Id);
            return new TeamMemberDto(m.Id, m.UserName, m.Name, m.Email, m.Role, m.Status.ToString(), s?.Open ?? 0, s?.Completed ?? 0, s?.Overdue ?? 0);
        }).ToList();
        return new TeamDetailDto(team, memberDtos);
    }

    [HttpPost]
    [RequirePermission(AppModules.Teams, PermissionAction.Add)]
    public async Task<TeamDto> Create(TeamRequest req)
    {
        var name = req.Name.Trim();
        if (await _db.Teams.AnyAsync(t => t.Name.ToLower() == name.ToLower())) throw AppException.Conflict("A team with this name already exists.");
        await ValidateLead(req.LeadId);
        var team = new Team { Name = name, Description = req.Description?.Trim(), LeadId = req.LeadId, IsActive = req.IsActive };
        _db.Teams.Add(team);
        await _db.SaveChangesAsync();
        await AddLeadAsMember(team);
        await _audit.LogAsync(AuditActions.TeamCreated, "Team", team.Id, $"Created team {team.Name}");
        return (await QueryTeams(_db.Teams.Where(t => t.Id == team.Id))).First();
    }

    [HttpPut("{id:int}")]
    [RequirePermission(AppModules.Teams, PermissionAction.Edit)]
    public async Task<TeamDto> Update(int id, TeamRequest req)
    {
        var team = await _db.Teams.FirstOrDefaultAsync(t => t.Id == id) ?? throw AppException.NotFound("Team");
        var name = req.Name.Trim();
        if (await _db.Teams.AnyAsync(t => t.Id != id && t.Name.ToLower() == name.ToLower())) throw AppException.Conflict("A team with this name already exists.");
        await ValidateLead(req.LeadId);
        team.Name = name;
        team.Description = req.Description?.Trim();
        team.LeadId = req.LeadId;
        team.IsActive = req.IsActive;
        await _db.SaveChangesAsync();
        await AddLeadAsMember(team);
        await _audit.LogAsync(AuditActions.TeamUpdated, "Team", id, $"Updated team {team.Name}");
        return (await QueryTeams(_db.Teams.Where(t => t.Id == id))).First();
    }

    [HttpDelete("{id:int}")]
    [RequirePermission(AppModules.Teams, PermissionAction.Delete)]
    public async Task<IActionResult> Delete(int id)
    {
        var team = await _db.Teams.Include(t => t.Members).FirstOrDefaultAsync(t => t.Id == id) ?? throw AppException.NotFound("Team");
        foreach (var m in team.Members) m.TeamId = null;
        await _db.Tasks.Where(t => t.TeamId == id).ForEachAsync(t => t.TeamId = null);
        _db.Teams.Remove(team);
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.TeamDeleted, "Team", id, $"Deleted team {team.Name}");
        return NoContent();
    }

    /// <summary>Adds users to the team (moving them from their previous team).</summary>
    [HttpPost("{id:int}/members")]
    [RequirePermission(AppModules.Teams, PermissionAction.Assign)]
    public async Task<IActionResult> AddMembers(int id, TeamMembersRequest req)
    {
        var team = await _db.Teams.FirstOrDefaultAsync(t => t.Id == id) ?? throw AppException.NotFound("Team");
        var users = await _db.Users.Where(u => req.UserIds.Contains(u.Id)).ToListAsync();
        foreach (var u in users) u.TeamId = id;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.TeamMembersChanged, "Team", id,
            $"Added {string.Join(", ", users.Select(u => u.UserName))} to {team.Name}");
        return NoContent();
    }

    [HttpDelete("{id:int}/members/{userId:int}")]
    [RequirePermission(AppModules.Teams, PermissionAction.Assign)]
    public async Task<IActionResult> RemoveMember(int id, int userId)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.TeamId == id) ?? throw AppException.NotFound("Team member");
        user.TeamId = null;
        var team = await _db.Teams.FirstAsync(t => t.Id == id);
        if (team.LeadId == userId) team.LeadId = null;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.TeamMembersChanged, "Team", id, $"Removed {user.UserName} from {team.Name}");
        return NoContent();
    }

    private async Task ValidateLead(int? leadId)
    {
        if (leadId is null) return;
        if (!await _db.Users.AnyAsync(u => u.Id == leadId && u.Status == UserStatus.Active))
            throw new AppException("Team lead must be an active user.");
    }

    private async Task AddLeadAsMember(Team team)
    {
        if (team.LeadId is null) return;
        var lead = await _db.Users.FirstAsync(u => u.Id == team.LeadId);
        if (lead.TeamId == null) { lead.TeamId = team.Id; await _db.SaveChangesAsync(); }
    }
}
