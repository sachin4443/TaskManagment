using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TodoReport.Api.Domain;
using TodoReport.Api.Services;

namespace TodoReport.Tests;

public class SetupAndAuthTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;
    public SetupAndAuthTests(TestApp app) => _app = app;

    [Fact]
    public async Task Setup_wizard_creates_root_admin_once_and_seeds_reference_data()
    {
        var client = _app.CreateClient();
        await _app.RootClientAsync();

        var status = await TestApp.ReadJson(await client.GetAsync("/api/setup/status"));
        Assert.False(status.GetProperty("needsSetup").GetBoolean());
        Assert.Equal("ToDo Report", status.GetProperty("appName").GetString());

        var again = await client.PostAsJsonAsync("/api/setup", new { userName = "other", name = "Other", email = "o@example.com", password = "Another1!" });
        await TestApp.AssertStatus(again, HttpStatusCode.Conflict);

        var (roots, roles, templates) = await _app.WithDb(async db => (
            await db.Users.CountAsync(u => u.IsRootAdmin), await db.Roles.CountAsync(), await db.EmailTemplates.CountAsync()));
        Assert.Equal(1, roots);
        Assert.Equal(3, roles);
        Assert.True(templates >= 10);
        var hash = await _app.WithDb(db => db.Users.Where(u => u.IsRootAdmin).Select(u => u.PasswordHash).FirstAsync());
        Assert.DoesNotContain(TestApp.RootPassword, hash);
    }

    [Fact]
    public async Task Setup_rejects_weak_password()
    {
        using var app = new TestApp();
        var res = await app.CreateClient().PostAsJsonAsync("/api/setup", new { userName = "root", name = "Root", email = "r@example.com", password = "password" });
        await TestApp.AssertStatus(res, HttpStatusCode.BadRequest);
        Assert.Contains("uppercase", (await TestApp.ReadJson(res)).GetProperty("message").GetString());
    }

    [Fact]
    public async Task Self_registered_user_cannot_log_in_until_approved()
    {
        var admin = await _app.RootClientAsync();
        var anon = _app.CreateClient();
        var reg = await anon.PostAsJsonAsync("/api/auth/register", new { userName = "pending1", name = "Pending User", email = "pending1@example.com", password = "Pending1!" });
        await TestApp.AssertStatus(reg, HttpStatusCode.OK);

        var login = await anon.PostAsJsonAsync("/api/auth/login", new { login = "pending1", password = "Pending1!" });
        await TestApp.AssertStatus(login, HttpStatusCode.Forbidden);
        Assert.Equal("pending", (await TestApp.ReadJson(login)).GetProperty("code").GetString());

        // Approvers receive an in-app notification.
        var notes = await TestApp.ReadJson(await admin.GetAsync("/api/notifications"));
        Assert.True(notes.GetProperty("unread").GetInt32() >= 1);

        var id = await _app.WithDb(db => db.Users.Where(u => u.UserName == "pending1").Select(u => u.Id).FirstAsync());
        await TestApp.AssertStatus(await admin.PostAsync($"/api/users/{id}/approve", null), HttpStatusCode.OK);

        var ok = await anon.PostAsJsonAsync("/api/auth/login", new { login = "pending1@example.com", password = "Pending1!" });
        await TestApp.AssertStatus(ok, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Rejected_user_cannot_log_in()
    {
        var admin = await _app.RootClientAsync();
        var anon = _app.CreateClient();
        await anon.PostAsJsonAsync("/api/auth/register", new { userName = "rej1", name = "Rejected User", email = "rej1@example.com", password = "Reject11!" });
        var id = await _app.WithDb(db => db.Users.Where(u => u.UserName == "rej1").Select(u => u.Id).FirstAsync());
        await TestApp.AssertStatus(await admin.PostAsJsonAsync($"/api/users/{id}/reject", new { reason = "Unknown person" }), HttpStatusCode.OK);
        var login = await anon.PostAsJsonAsync("/api/auth/login", new { login = "rej1", password = "Reject11!" });
        await TestApp.AssertStatus(login, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Duplicate_registration_is_rejected()
    {
        await _app.RootClientAsync();
        var anon = _app.CreateClient();
        await anon.PostAsJsonAsync("/api/auth/register", new { userName = "dup1", name = "Dup", email = "dup1@example.com", password = "Dupdup11!" });
        var again = await anon.PostAsJsonAsync("/api/auth/register", new { userName = "DUP1", name = "Dup", email = "dup2@example.com", password = "Dupdup11!" });
        await TestApp.AssertStatus(again, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Invalid_credentials_return_401_and_lock_out_after_repeated_failures()
    {
        var admin = await _app.RootClientAsync();
        await _app.CreateUserAsync(admin, "locky");
        var anon = _app.CreateClient();
        for (var i = 0; i < 5; i++)
            await TestApp.AssertStatus(await anon.PostAsJsonAsync("/api/auth/login", new { login = "locky", password = "Wrong123!" }), HttpStatusCode.Unauthorized);
        var locked = await anon.PostAsJsonAsync("/api/auth/login", new { login = "locky", password = "UserPass1!" });
        await TestApp.AssertStatus(locked, (HttpStatusCode)423);

        await TestApp.AssertStatus(await anon.PostAsJsonAsync("/api/auth/login", new { login = "nobody", password = "Whatever1!" }), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Deactivated_user_token_is_rejected_immediately()
    {
        var admin = await _app.RootClientAsync();
        var id = await _app.CreateUserAsync(admin, "deact1");
        var user = await _app.LoginAsync("deact1", "UserPass1!");
        await TestApp.AssertStatus(await user.GetAsync("/api/auth/me"), HttpStatusCode.OK);

        await TestApp.AssertStatus(await admin.PostAsJsonAsync($"/api/users/{id}/deactivate", new { reason = "Left" }), HttpStatusCode.OK);
        await TestApp.AssertStatus(await user.GetAsync("/api/auth/me"), HttpStatusCode.Unauthorized);
        var login = await _app.CreateClient().PostAsJsonAsync("/api/auth/login", new { login = "deact1", password = "UserPass1!" });
        await TestApp.AssertStatus(login, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Password_reset_token_is_single_use()
    {
        var admin = await _app.RootClientAsync();
        await _app.CreateUserAsync(admin, "resetme");
        var anon = _app.CreateClient();
        var forgot = await anon.PostAsJsonAsync("/api/auth/forgot-password", new { login = "resetme" });
        await TestApp.AssertStatus(forgot, HttpStatusCode.OK);
        var unknown = await anon.PostAsJsonAsync("/api/auth/forgot-password", new { login = "ghost" });
        Assert.Equal(await forgot.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());

        string token;
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TodoReport.Api.Data.AppDbContext>();
            var resets = scope.ServiceProvider.GetRequiredService<PasswordResetService>();
            token = await resets.CreateTokenAsync(await db.Users.FirstAsync(u => u.UserName == "resetme"), TimeSpan.FromMinutes(5));
        }
        await TestApp.AssertStatus(await anon.PostAsJsonAsync("/api/auth/reset-password", new { token, password = "NewPass22!" }), HttpStatusCode.OK);
        await TestApp.AssertStatus(await anon.PostAsJsonAsync("/api/auth/reset-password", new { token, password = "NewPass33!" }), HttpStatusCode.BadRequest);
        await _app.LoginAsync("resetme", "NewPass22!");
    }

    [Fact]
    public async Task Change_password_invalidates_old_tokens()
    {
        var admin = await _app.RootClientAsync();
        await _app.CreateUserAsync(admin, "changer");
        var oldSession = await _app.LoginAsync("changer", "UserPass1!");
        var session = await _app.LoginAsync("changer", "UserPass1!");
        var res = await session.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = "UserPass1!", newPassword = "Changed11!" });
        await TestApp.AssertStatus(res, HttpStatusCode.OK);
        await TestApp.AssertStatus(await oldSession.GetAsync("/api/auth/me"), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public void Password_policy_matches_requirements()
    {
        Assert.NotEmpty(PasswordService.Validate("short1A"));
        Assert.NotEmpty(PasswordService.Validate("nouppercase1"));
        Assert.Empty(PasswordService.Validate("Valid1234"));
        Assert.Empty(PasswordService.Validate(PasswordService.GenerateRandom()));
    }
}
