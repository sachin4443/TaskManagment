using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;
using TodoReport.Api.Services.Email;

namespace TodoReport.Tests;

/// <summary>Captures emails instead of sending them.</summary>
public class FakeEmailTransport : IEmailTransport
{
    public List<EmailJob> Sent { get; } = new();
    public Task SendAsync(EmailSettings settings, string? password, EmailJob job, CancellationToken ct)
    {
        lock (Sent) Sent.Add(job);
        return Task.CompletedTask;
    }
}

/// <summary>Application host backed by an isolated in-memory database and temp storage.</summary>
public class TestApp : WebApplicationFactory<Program>
{
    public const string RootPassword = "RootPass1!";
    public readonly string StorageRoot = Path.Combine(Path.GetTempPath(), "todo-report-tests", Guid.NewGuid().ToString("N"));
    public FakeEmailTransport Email { get; } = new();

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Database:Provider", "InMemory");
        builder.UseSetting("Database:Name", $"tests-{Guid.NewGuid():N}");
        builder.UseSetting("Storage:Root", StorageRoot);
        builder.UseSetting("Reminders:Enabled", "false");
        builder.UseSetting("RateLimiting:AuthPermitPerMinute", "10000");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEmailTransport>();
            services.AddSingleton<IEmailTransport>(Email);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        try { Directory.Delete(StorageRoot, true); } catch { /* ignore */ }
    }

    public async Task WithDb(Func<AppDbContext, Task> action)
    {
        using var scope = Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public async Task<T> WithDb<T>(Func<AppDbContext, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public async Task<HttpClient> RootClientAsync()
    {
        var client = CreateClient();
        var status = await client.GetFromJsonAsync<JsonElement>("/api/setup/status");
        if (status.GetProperty("needsSetup").GetBoolean())
        {
            var res = await client.PostAsJsonAsync("/api/setup", new { userName = "root", name = "Root Admin", email = "root@example.com", password = RootPassword });
            res.EnsureSuccessStatusCode();
        }
        return await LoginAsync("root", RootPassword);
    }

    public async Task<HttpClient> LoginAsync(string login, string password)
    {
        var client = CreateClient();
        var res = await client.PostAsJsonAsync("/api/auth/login", new { login, password });
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException($"Login failed {res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("token").GetString());
        return client;
    }

    /// <summary>Creates an active user with the given role through the API and returns its id.</summary>
    public async Task<int> CreateUserAsync(HttpClient admin, string userName, string roleName = SystemRoles.Employee, int? teamId = null,
        string password = "UserPass1!")
    {
        var roleId = await WithDb(db => db.Roles.Where(r => r.Name == roleName).Select(r => r.Id).FirstAsync());
        var res = await admin.PostAsJsonAsync("/api/users", new
        {
            userName, name = $"{userName} Name", email = $"{userName}@example.com", roleId, teamId, password, sendWelcomeEmail = false
        });
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    public static async Task<JsonElement> ReadJson(HttpResponseMessage res) =>
        await res.Content.ReadFromJsonAsync<JsonElement>(Json);

    public static async Task AssertStatus(HttpResponseMessage res, HttpStatusCode expected) =>
        Assert.True(res.StatusCode == expected, $"Expected {expected} but got {(int)res.StatusCode} {res.StatusCode}: {await res.Content.ReadAsStringAsync()}");
}
