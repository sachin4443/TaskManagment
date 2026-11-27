using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;
using TodoReport.Api.Infrastructure;

namespace TodoReport.Api.Services;

/// <summary>
/// Prevents privilege escalation: a non-root user may only assign roles whose rights are a subset of their own,
/// and may never manage the Root Admin or users holding rights they do not have.
/// </summary>
public class RoleGuard
{
    private readonly AppDbContext _db;
    private readonly CurrentUser _current;

    public RoleGuard(AppDbContext db, CurrentUser current)
    {
        _db = db;
        _current = current;
    }

    public async Task<bool> CanAssignRoleAsync(Role role)
    {
        var mine = await _current.GetPermissionsAsync();
        if (mine.IsRoot) return true;
        var rolePerms = await _db.RolePermissions.AsNoTracking().Where(p => p.RoleId == role.Id).ToListAsync();
        return rolePerms.All(p => (mine.Get(p.Module) & p.Actions) == p.Actions);
    }

    public async Task EnsureCanAssignRoleAsync(int roleId)
    {
        var role = await _db.Roles.AsNoTracking().FirstOrDefaultAsync(r => r.Id == roleId) ?? throw new AppException("Role does not exist.");
        if (!await CanAssignRoleAsync(role))
            throw AppException.Forbidden($"You are not allowed to assign the role '{role.Name}'.");
    }

    public async Task EnsureCanManageAsync(User target)
    {
        var mine = await _current.GetPermissionsAsync();
        if (mine.IsRoot) return;
        if (target.IsRootAdmin) throw AppException.Forbidden("The Root Admin account can only be changed by the Root Admin.");
        var targetPerms = await PermissionResolver.ResolveAsync(_db, target);
        foreach (var (module, actions) in targetPerms.Modules)
            if ((mine.Get(module) & actions) != actions)
                throw AppException.Forbidden("You cannot manage a user who has rights you do not have.");
    }
}
