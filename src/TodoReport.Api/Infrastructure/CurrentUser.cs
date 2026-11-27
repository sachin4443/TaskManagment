using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;

namespace TodoReport.Api.Infrastructure;

public sealed class PermissionSet
{
    public bool IsRoot { get; init; }
    public Dictionary<string, PermissionAction> Modules { get; init; } = new();

    public bool Has(string module, PermissionAction action)
    {
        if (IsRoot) return true;
        return Modules.TryGetValue(module, out var a) && (a & action) == action;
    }

    public PermissionAction Get(string module) =>
        IsRoot ? AppModules.Supported(module) : Modules.GetValueOrDefault(module);

    public bool HasAnyAdminRight =>
        IsRoot || Modules.Any(kv => kv.Value != PermissionAction.None);
}

/// <summary>Request-scoped accessor for the authenticated user and their effective permissions.</summary>
public class CurrentUser
{
    private readonly IHttpContextAccessor _http;
    private readonly AppDbContext _db;
    private User? _user;
    private bool _loaded;
    private PermissionSet? _perms;

    public CurrentUser(IHttpContextAccessor http, AppDbContext db)
    {
        _http = http;
        _db = db;
    }

    public int? Id
    {
        get
        {
            var v = _http.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier)
                    ?? _http.HttpContext?.User.FindFirstValue("sub");
            return int.TryParse(v, out var id) ? id : null;
        }
    }

    public int RequiredId => Id ?? throw new AppException("Not authenticated.", StatusCodes.Status401Unauthorized);

    public string? IpAddress => _http.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public async Task<User?> GetAsync()
    {
        if (_loaded) return _user;
        _loaded = true;
        var id = Id;
        if (id is null) return null;
        _user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
        return _user;
    }

    public async Task<User> GetRequiredAsync() =>
        await GetAsync() ?? throw new AppException("Not authenticated.", StatusCodes.Status401Unauthorized);

    public async Task<PermissionSet> GetPermissionsAsync()
    {
        if (_perms != null) return _perms;
        var user = await GetAsync();
        if (user is null) return _perms = new PermissionSet();
        _perms = await PermissionResolver.ResolveAsync(_db, user);
        return _perms;
    }

    public async Task<bool> HasAsync(string module, PermissionAction action) =>
        (await GetPermissionsAsync()).Has(module, action);

    public async Task EnsureAsync(string module, PermissionAction action)
    {
        if (!await HasAsync(module, action)) throw AppException.Forbidden();
    }
}

public static class PermissionResolver
{
    public static async Task<PermissionSet> ResolveAsync(AppDbContext db, User user)
    {
        if (user.IsRootAdmin) return new PermissionSet { IsRoot = true };

        var rolePerms = await db.RolePermissions.AsNoTracking().Where(p => p.RoleId == user.RoleId).ToListAsync();
        var userPerms = await db.UserPermissions.AsNoTracking().Where(p => p.UserId == user.Id).ToListAsync();

        var map = new Dictionary<string, PermissionAction>();
        foreach (var p in rolePerms.Concat<object>(userPerms))
        {
            var (module, actions) = p switch
            {
                RolePermission rp => (rp.Module, rp.Actions),
                UserPermission up => (up.Module, up.Actions),
                _ => ("", PermissionAction.None)
            };
            map[module] = map.GetValueOrDefault(module) | actions;
        }
        return new PermissionSet { Modules = map };
    }
}
