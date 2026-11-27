using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Domain;

namespace TodoReport.Tests;

public class PermissionTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;
    public PermissionTests(TestApp app) => _app = app;

    [Fact]
    public async Task Employee_cannot_access_admin_modules()
    {
        var admin = await _app.RootClientAsync();
        await _app.CreateUserAsync(admin, "plain");
        var emp = await _app.LoginAsync("plain", "UserPass1!");
        foreach (var url in new[] { "/api/users", "/api/audit-logs", "/api/settings/email" })
            await TestApp.AssertStatus(await emp.GetAsync(url), HttpStatusCode.Forbidden);
        await TestApp.AssertStatus(await emp.PutAsJsonAsync("/api/settings/site", new { appName = "Hacked" }), HttpStatusCode.Forbidden);
        await TestApp.AssertStatus(await _app.CreateClient().GetAsync("/api/tasks"), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Only_root_admin_can_manage_roles()
    {
        var root = await _app.RootClientAsync();
        await _app.CreateUserAsync(root, "admin1", SystemRoles.Admin);
        var admin = await _app.LoginAsync("admin1", "UserPass1!");
        var body = new { name = "Auditor", description = "Read-only", permissions = new Dictionary<string, string[]> { ["AuditLogs"] = new[] { "View", "Export" } } };
        await TestApp.AssertStatus(await admin.PostAsJsonAsync("/api/roles", body), HttpStatusCode.Forbidden);
        var created = await root.PostAsJsonAsync("/api/roles", body);
        await TestApp.AssertStatus(created, HttpStatusCode.OK);
        var perms = (await TestApp.ReadJson(created)).GetProperty("permissions").GetProperty("AuditLogs");
        Assert.Equal(2, perms.GetArrayLength());
    }

    [Fact]
    public async Task Unsupported_actions_are_ignored_and_unknown_modules_rejected()
    {
        var root = await _app.RootClientAsync();
        var res = await root.PostAsJsonAsync("/api/roles", new { name = "Weird", permissions = new Dictionary<string, string[]> { ["Reports"] = new[] { "View", "Delete" } } });
        var perms = (await TestApp.ReadJson(res)).GetProperty("permissions").GetProperty("Reports");
        Assert.Equal(1, perms.GetArrayLength());
        var bad = await root.PostAsJsonAsync("/api/roles", new { name = "Bad", permissions = new Dictionary<string, string[]> { ["Nope"] = new[] { "View" } } });
        await TestApp.AssertStatus(bad, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Non_root_cannot_grant_roles_with_more_rights_than_they_have()
    {
        var root = await _app.RootClientAsync();
        var roleRes = await root.PostAsJsonAsync("/api/roles", new
        {
            name = "User Manager",
            permissions = new Dictionary<string, string[]> { ["Users"] = new[] { "View", "Add", "Edit" } }
        });
        await TestApp.AssertStatus(roleRes, HttpStatusCode.OK);
        await _app.CreateUserAsync(root, "manager1", "User Manager");
        var manager = await _app.LoginAsync("manager1", "UserPass1!");

        var adminRoleId = await _app.WithDb(db => db.Roles.Where(r => r.Name == SystemRoles.Admin).Select(r => r.Id).FirstAsync());
        var escalate = await manager.PostAsJsonAsync("/api/users", new { userName = "sneaky", name = "Sneaky", email = "sneaky@example.com", roleId = adminRoleId, sendWelcomeEmail = false });
        await TestApp.AssertStatus(escalate, HttpStatusCode.Forbidden);

        var employeeRoleId = await _app.WithDb(db => db.Roles.Where(r => r.Name == SystemRoles.Employee).Select(r => r.Id).FirstAsync());
        var ok = await manager.PostAsJsonAsync("/api/users", new { userName = "fine1", name = "Fine", email = "fine1@example.com", roleId = employeeRoleId, sendWelcomeEmail = false });
        await TestApp.AssertStatus(ok, HttpStatusCode.Created);

        // Cannot touch the Root Admin.
        var rootId = await _app.WithDb(db => db.Users.Where(u => u.IsRootAdmin).Select(u => u.Id).FirstAsync());
        var edit = await manager.PutAsJsonAsync($"/api/users/{rootId}", new { name = "Renamed Root", email = "root@example.com", roleId = adminRoleId });
        await TestApp.AssertStatus(edit, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Root_can_grant_custom_user_permissions()
    {
        var root = await _app.RootClientAsync();
        var id = await _app.CreateUserAsync(root, "auditor1");
        var before = await _app.LoginAsync("auditor1", "UserPass1!");
        await TestApp.AssertStatus(await before.GetAsync("/api/audit-logs"), HttpStatusCode.Forbidden);

        var res = await root.PutAsJsonAsync($"/api/users/{id}/permissions",
            new { permissions = new Dictionary<string, string[]> { ["AuditLogs"] = new[] { "View" } } });
        await TestApp.AssertStatus(res, HttpStatusCode.OK);

        // Permission change rotates the security stamp: old session ends, new session has the right.
        await TestApp.AssertStatus(await before.GetAsync("/api/auth/me"), HttpStatusCode.Unauthorized);
        var after = await _app.LoginAsync("auditor1", "UserPass1!");
        await TestApp.AssertStatus(await after.GetAsync("/api/audit-logs"), HttpStatusCode.OK);
        var me = await TestApp.ReadJson(await after.GetAsync("/api/auth/me"));
        Assert.Equal("View", me.GetProperty("permissions").GetProperty("AuditLogs")[0].GetString());
    }

    [Fact]
    public async Task Root_admin_cannot_be_deactivated_or_deleted()
    {
        var root = await _app.RootClientAsync();
        var rootId = await _app.WithDb(db => db.Users.Where(u => u.IsRootAdmin).Select(u => u.Id).FirstAsync());
        await TestApp.AssertStatus(await root.PostAsJsonAsync($"/api/users/{rootId}/deactivate", new { }), HttpStatusCode.BadRequest);
        await TestApp.AssertStatus(await root.DeleteAsync($"/api/users/{rootId}"), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Admin_actions_are_audited()
    {
        var root = await _app.RootClientAsync();
        await _app.CreateUserAsync(root, "audited1");
        var logs = await TestApp.ReadJson(await root.GetAsync("/api/audit-logs?search=audited1"));
        Assert.True(logs.GetProperty("total").GetInt32() >= 1);
        Assert.Contains(logs.GetProperty("items").EnumerateArray(), l => l.GetProperty("action").GetString() == "User.Created");
    }
}
