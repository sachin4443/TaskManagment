using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Domain;
using TodoReport.Api.Services.Email;

namespace TodoReport.Api.Data;

/// <summary>Applies migrations and seeds reference data (roles, settings, templates). Never creates user accounts.</summary>
public static class DbInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, ILogger logger)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        if (db.Database.IsRelational())
        {
            var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
            if (pending.Count > 0)
                logger.LogInformation("Applying {Count} database migration(s): {Migrations}", pending.Count, string.Join(", ", pending));
            await db.Database.MigrateAsync();
        }
        else
        {
            await db.Database.EnsureCreatedAsync();
        }

        await SeedAsync(db);
    }

    public static async Task SeedAsync(AppDbContext db)
    {
        await EnsureRole(db, SystemRoles.Admin, "Administrators with full access to all modules.", new()
        {
            [AppModules.Users] = PermissionAction.All,
            [AppModules.Teams] = AppModules.Supported(AppModules.Teams),
            [AppModules.Roles] = PermissionAction.View,
            [AppModules.Tasks] = PermissionAction.All,
            [AppModules.Reports] = AppModules.Supported(AppModules.Reports),
            [AppModules.EmailSettings] = AppModules.Supported(AppModules.EmailSettings),
            [AppModules.SiteSettings] = AppModules.Supported(AppModules.SiteSettings),
            [AppModules.AuditLogs] = AppModules.Supported(AppModules.AuditLogs),
        });
        await EnsureRole(db, SystemRoles.TeamLead, "Leads a team: creates and assigns tasks for the teams they lead.", new()
        {
            [AppModules.Tasks] = PermissionAction.Add | PermissionAction.Edit | PermissionAction.Assign | PermissionAction.Approve | PermissionAction.Export,
            [AppModules.Teams] = PermissionAction.View,
        });
        await EnsureRole(db, SystemRoles.Employee, "Works on assigned tasks.", new());

        if (!await db.SiteSettings.AnyAsync())
            db.SiteSettings.Add(new SiteSettings { Id = 1, AppName = "ToDo Report", FooterText = $"© {DateTime.UtcNow.Year} ToDo Report. All rights reserved." });
        if (!await db.EmailSettings.AnyAsync())
            db.EmailSettings.Add(new EmailSettings { Id = 1 });

        var existing = await db.EmailTemplates.Select(t => t.EventKey).ToListAsync();
        foreach (var e in EmailEvents.All.Where(e => !existing.Contains(e.Key)))
            db.EmailTemplates.Add(new EmailTemplate
            {
                EventKey = e.Key,
                Name = e.Name,
                Subject = e.DefaultSubject,
                Body = e.DefaultBody,
                IsEnabled = true
            });

        await db.SaveChangesAsync();
    }

    private static async Task EnsureRole(AppDbContext db, string name, string description, Dictionary<string, PermissionAction> perms)
    {
        if (await db.Roles.AnyAsync(r => r.Name == name)) return;
        db.Roles.Add(new Role
        {
            Name = name,
            Description = description,
            IsSystem = true,
            Permissions = perms.Where(p => p.Value != PermissionAction.None)
                .Select(p => new RolePermission { Module = p.Key, Actions = p.Value }).ToList()
        });
        await db.SaveChangesAsync();
    }
}
