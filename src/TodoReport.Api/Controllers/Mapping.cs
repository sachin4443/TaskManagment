using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Contracts;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;
using TodoReport.Api.Infrastructure;

namespace TodoReport.Api.Controllers;

internal static class Mapping
{
    public static IQueryable<UserDto> ToDto(this IQueryable<User> q) => q.Select(u => new UserDto(
        u.Id, u.UserName, u.Name, u.Email, u.Mobile, u.TeamId, u.Team != null ? u.Team.Name : null, u.RoleId,
        u.Role.Name, u.Status, u.IsRootAdmin, u.StatusReason, u.CreatedAt, u.LastLoginAt, u.Permissions.Any()));

    public static async Task<MeDto> BuildMeAsync(AppDbContext db, User user)
    {
        var perms = await PermissionResolver.ResolveAsync(db, user);
        var role = await db.Roles.AsNoTracking().Where(r => r.Id == user.RoleId).Select(r => r.Name).FirstOrDefaultAsync() ?? "";
        var team = user.TeamId == null ? null : await db.Teams.AsNoTracking().Where(t => t.Id == user.TeamId).Select(t => t.Name).FirstOrDefaultAsync();
        var led = await db.Teams.AsNoTracking().Where(t => t.LeadId == user.Id).Select(t => t.Id).ToListAsync();
        var dict = perms.IsRoot
            ? AppModules.All.ToDictionary(m => m.Key, m => PermissionMapper.ToNames(m.SupportedActions))
            : PermissionMapper.ToDictionary(perms.Modules.Select(kv => (kv.Key, kv.Value)));
        return new MeDto(user.Id, user.UserName, user.Name, user.Email, user.Mobile, user.TeamId, team, user.RoleId,
            user.IsRootAdmin ? "Root Admin" : role, user.IsRootAdmin, led.Count > 0, led, dict);
    }

    public static Dictionary<string, string[]> ToPermissionDict(IEnumerable<RolePermission> perms) =>
        PermissionMapper.ToDictionary(perms.Select(p => (p.Module, p.Actions)));

    public static Dictionary<string, string[]> ToPermissionDict(IEnumerable<UserPermission> perms) =>
        PermissionMapper.ToDictionary(perms.Select(p => (p.Module, p.Actions)));

    /// <summary>Validates & normalizes a module => actions dictionary against the module catalog.</summary>
    public static Dictionary<string, PermissionAction> ParsePermissions(Dictionary<string, string[]>? input)
    {
        var result = new Dictionary<string, PermissionAction>();
        foreach (var (module, actions) in input ?? new())
        {
            if (!AppModules.IsValid(module)) throw new AppException($"Unknown module '{module}'.");
            var mask = PermissionMapper.FromNames(actions) & AppModules.Supported(module);
            if (mask != PermissionAction.None) result[module] = mask;
        }
        return result;
    }

    public static string NormalizeUserName(string s) => s.Trim().ToLowerInvariant();
    public static string NormalizeEmail(string s) => s.Trim().ToLowerInvariant();
    public static string? NormalizeMobile(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
