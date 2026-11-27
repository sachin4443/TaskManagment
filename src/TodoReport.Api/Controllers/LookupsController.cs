using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;
using TodoReport.Api.Infrastructure;
using TodoReport.Api.Services;

namespace TodoReport.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/lookups")]
public class LookupsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly CurrentUser _current;
    private readonly TaskService _tasks;

    public LookupsController(AppDbContext db, CurrentUser current, TaskService tasks)
    {
        _db = db;
        _current = current;
        _tasks = tasks;
    }

    public record UserOption(int Id, string Name, string UserName, int? TeamId, string? TeamName);

    /// <summary>Active users the caller may pick (e.g. as task assignee or filter).</summary>
    [HttpGet("users")]
    public async Task<List<UserOption>> Users([FromQuery] int? teamId = null)
    {
        var perms = await _current.GetPermissionsAsync();
        var me = _current.RequiredId;
        var q = _db.Users.AsNoTracking().Where(u => u.Status == UserStatus.Active);
        if (!perms.Has(AppModules.Tasks, PermissionAction.View) && !perms.Has(AppModules.Users, PermissionAction.View)
            && !perms.Has(AppModules.Teams, PermissionAction.View))
        {
            var led = await _tasks.LedTeamIdsAsync();
            q = q.Where(u => u.Id == me || (u.TeamId != null && led.Contains(u.TeamId.Value)));
        }
        if (teamId != null) q = q.Where(u => u.TeamId == teamId);
        return await q.OrderBy(u => u.Name)
            .Select(u => new UserOption(u.Id, u.Name, u.UserName, u.TeamId, u.Team != null ? u.Team.Name : null)).ToListAsync();
    }
}
