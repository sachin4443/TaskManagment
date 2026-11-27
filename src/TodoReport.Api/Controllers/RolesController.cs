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
[Route("api/roles")]
public class RolesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AuditService _audit;
    private readonly RoleGuard _guard;
    private readonly CurrentUser _current;

    public RolesController(AppDbContext db, AuditService audit, RoleGuard guard, CurrentUser current)
    {
        _db = db;
        _audit = audit;
        _guard = guard;
        _current = current;
    }

    [HttpGet("modules")]
    public IEnumerable<ModuleDto> Modules() =>
        AppModules.All.Select(m => new ModuleDto(m.Key, m.Name, PermissionMapper.ToNames(m.SupportedActions)));

    private async Task<List<RoleDto>> Query(IQueryable<Role> roles)
    {
        var list = await roles.AsNoTracking().Include(r => r.Permissions).OrderBy(r => r.Name)
            .Select(r => new { Role = r, Users = r.Users.Count(u => !u.IsRootAdmin) }).ToListAsync();
        return list.Select(x => new RoleDto(x.Role.Id, x.Role.Name, x.Role.Description, x.Role.IsSystem, x.Users,
            Mapping.ToPermissionDict(x.Role.Permissions))).ToList();
    }

    /// <summary>
    /// Everyone with Users.View/Add/Edit can list roles (needed in user forms); the list is marked with whether the
    /// caller may assign each role.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> List()
    {
        var perms = await _current.GetPermissionsAsync();
        if (!perms.Has(AppModules.Roles, PermissionAction.View) && perms.Get(AppModules.Users) == PermissionAction.None)
            throw AppException.Forbidden();
        var roles = await Query(_db.Roles);
        var result = new List<object>();
        foreach (var r in roles)
        {
            var role = await _db.Roles.AsNoTracking().FirstAsync(x => x.Id == r.Id);
            result.Add(new { r.Id, r.Name, r.Description, r.IsSystem, r.UserCount, r.Permissions, CanAssign = await _guard.CanAssignRoleAsync(role) });
        }
        return Ok(result);
    }

    [HttpPost]
    [RootAdminOnly]
    public async Task<RoleDto> Create(RoleRequest req)
    {
        var name = req.Name.Trim();
        if (await _db.Roles.AnyAsync(r => r.Name.ToLower() == name.ToLower())) throw AppException.Conflict("A role with this name already exists.");
        var role = new Role { Name = name, Description = req.Description?.Trim() };
        foreach (var (module, actions) in Mapping.ParsePermissions(req.Permissions))
            role.Permissions.Add(new RolePermission { Module = module, Actions = actions });
        _db.Roles.Add(role);
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.RoleCreated, "Role", role.Id, Describe(role));
        return (await Query(_db.Roles.Where(r => r.Id == role.Id))).First();
    }

    [HttpPut("{id:int}")]
    [RootAdminOnly]
    public async Task<RoleDto> Update(int id, RoleRequest req)
    {
        var role = await _db.Roles.Include(r => r.Permissions).FirstOrDefaultAsync(r => r.Id == id) ?? throw AppException.NotFound("Role");
        var name = req.Name.Trim();
        if (role.IsSystem && name != role.Name) throw new AppException("System roles cannot be renamed.");
        if (await _db.Roles.AnyAsync(r => r.Id != id && r.Name.ToLower() == name.ToLower())) throw AppException.Conflict("A role with this name already exists.");
        role.Name = name;
        role.Description = req.Description?.Trim();
        _db.RolePermissions.RemoveRange(role.Permissions);
        role.Permissions.Clear();
        foreach (var (module, actions) in Mapping.ParsePermissions(req.Permissions))
            role.Permissions.Add(new RolePermission { Module = module, Actions = actions });
        // Force re-login of users holding this role so the new rights apply consistently.
        await _db.Users.Where(u => u.RoleId == id && !u.IsRootAdmin).ForEachAsync(u => u.SecurityStamp = Guid.NewGuid().ToString("N"));
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.RoleUpdated, "Role", id, Describe(role));
        return (await Query(_db.Roles.Where(r => r.Id == id))).First();
    }

    [HttpDelete("{id:int}")]
    [RootAdminOnly]
    public async Task<IActionResult> Delete(int id)
    {
        var role = await _db.Roles.FirstOrDefaultAsync(r => r.Id == id) ?? throw AppException.NotFound("Role");
        if (role.IsSystem) throw new AppException("System roles cannot be deleted.");
        if (await _db.Users.AnyAsync(u => u.RoleId == id)) throw new AppException("This role is assigned to users. Reassign them first.");
        _db.Roles.Remove(role);
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.RoleDeleted, "Role", id, $"Deleted role {role.Name}");
        return NoContent();
    }

    private static string Describe(Role r) =>
        $"{r.Name}: " + string.Join("; ", r.Permissions.Select(p => $"{p.Module}={string.Join("|", PermissionMapper.ToNames(p.Actions))}"));
}
