using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;
using TodoReport.Api.Services;
using TodoReport.Api.Services.Email;

namespace TodoReport.Tests;

public class ServiceTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;
    public ServiceTests(TestApp app) => _app = app;

    [Fact]
    public void Template_renderer_html_encodes_values_in_body_only()
    {
        var model = new Dictionary<string, string?> { ["Name"] = "<script>alert(1)</script>", ["Title"] = "A & B" };
        var body = TemplateRenderer.Render("<p>Hi {{Name}}</p>{{ Missing }}", model, htmlEncode: true);
        Assert.Equal("<p>Hi &lt;script&gt;alert(1)&lt;/script&gt;</p>", body);
        Assert.Equal("Task A & B", TemplateRenderer.Render("Task {{Title}}", model, htmlEncode: false));
    }

    [Fact]
    public void Every_email_event_has_default_template()
    {
        Assert.All(EmailEvents.All, e =>
        {
            Assert.False(string.IsNullOrWhiteSpace(e.DefaultSubject));
            Assert.Contains("{{AppName}}", e.DefaultBody);
        });
        Assert.Equal(EmailEvents.All.Count, EmailEvents.All.Select(e => e.Key).Distinct().Count());
    }

    [Theory]
    [InlineData("report.pdf", true)]
    [InlineData("photo.JPG", true)]
    [InlineData("archive.zip", true)]
    [InlineData("installer.exe", false)]
    [InlineData("script.ps1", false)]
    [InlineData("page.html", false)]
    [InlineData("noext", false)]
    public void Attachment_extension_policy(string name, bool allowed)
    {
        var storage = _app.Services.GetRequiredService<FileStorageService>();
        var file = new Microsoft.AspNetCore.Http.FormFile(new MemoryStream(new byte[] { 1, 2, 3 }), 0, 3, "files", name);
        if (allowed) storage.ValidateAttachment(file);
        else Assert.Throws<TodoReport.Api.Infrastructure.AppException>(() => storage.ValidateAttachment(file));
    }

    [Fact]
    public void File_names_are_sanitized()
    {
        Assert.Equal("passwd", FileStorageService.SanitizeFileName("../../etc/passwd"));
        Assert.Equal("evil.txt", FileStorageService.SanitizeFileName("..\\..\\evil.txt"));
        Assert.Equal("file", FileStorageService.SanitizeFileName("..."));
    }

    [Fact]
    public async Task Reminder_processor_notifies_upcoming_and_overdue_tasks_once_per_interval()
    {
        var root = await _app.RootClientAsync();
        var empId = await _app.CreateUserAsync(root, "remind1");
        var soon = await TestApp.ReadJson(await root.PostAsJsonAsync("/api/tasks", new { title = "Due soon", assigneeId = empId, dueDate = DateTime.UtcNow.AddHours(6) }));
        var late = await TestApp.ReadJson(await root.PostAsJsonAsync("/api/tasks", new { title = "Late one", assigneeId = empId, dueDate = DateTime.UtcNow.AddHours(-2) }));
        await root.PostAsJsonAsync("/api/tasks", new { title = "Far away", assigneeId = empId, dueDate = DateTime.UtcNow.AddDays(10) });

        async Task<ReminderProcessor.Result> Run(DateTime now)
        {
            using var scope = _app.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<ReminderProcessor>().RunAsync(now);
        }

        var first = await Run(DateTime.UtcNow);
        Assert.True(first.Reminders >= 1);
        Assert.True(first.OverdueAlerts >= 1);
        var second = await Run(DateTime.UtcNow.AddMinutes(30));
        Assert.Equal(0, second.Reminders);
        Assert.Equal(0, second.OverdueAlerts);

        var notes = await _app.WithDb(db => db.Notifications.Where(n => n.UserId == empId).ToListAsync());
        Assert.Contains(notes, n => n.Type == NotificationType.DeadlineUpcoming && n.TaskId == soon.GetProperty("id").GetInt32());
        Assert.Contains(notes, n => n.Type == NotificationType.Overdue && n.TaskId == late.GetProperty("id").GetInt32());
        Assert.DoesNotContain(notes, n => n.Message.Contains("Far away") && n.Type is NotificationType.DeadlineUpcoming or NotificationType.Overdue);

        // Completed tasks are never reminded.
        await root.PostAsJsonAsync($"/api/tasks/{late.GetProperty("id").GetInt32()}/status", new { status = "Completed" });
        await Run(DateTime.UtcNow.AddDays(3));
        var lateAlerts = await _app.WithDb(db => db.Notifications.CountAsync(n => n.TaskId == late.GetProperty("id").GetInt32() && n.Type == NotificationType.Overdue && n.UserId == empId));
        Assert.Equal(1, lateAlerts);
    }

    [Fact]
    public async Task Disabled_email_event_is_logged_as_skipped()
    {
        var root = await _app.RootClientAsync();
        await root.PutAsJsonAsync("/api/settings/email", new { enabled = true, smtpHost = "smtp.test", smtpPort = 25, security = "None", senderName = "ToDo", senderEmail = "noreply@example.com" });
        var tpl = await TestApp.ReadJson(await root.GetAsync("/api/settings/email/templates"));
        var assigned = tpl.EnumerateArray().First(t => t.GetProperty("eventKey").GetString() == EmailEvents.TaskAssigned);
        await TestApp.AssertStatus(await root.PutAsJsonAsync($"/api/settings/email/templates/{EmailEvents.TaskAssigned}", new
        {
            isEnabled = false, subject = assigned.GetProperty("subject").GetString(), body = assigned.GetProperty("body").GetString()
        }), HttpStatusCode.OK);

        var empId = await _app.CreateUserAsync(root, "skipmail");
        await root.PostAsJsonAsync("/api/tasks", new { title = "Quiet", assigneeId = empId });
        var log = await _app.WithDb(db => db.EmailLogs.Where(l => l.EventKey == EmailEvents.TaskAssigned && l.To.Contains("skipmail@")).FirstAsync());
        Assert.Equal(EmailLogStatus.Skipped, log.Status);

        await root.PutAsJsonAsync("/api/settings/email", new { enabled = false, senderName = "ToDo" });
    }

    [Fact]
    public async Task Smtp_password_is_encrypted_and_never_returned()
    {
        var root = await _app.RootClientAsync();
        await TestApp.AssertStatus(await root.PutAsJsonAsync("/api/settings/email", new
        {
            enabled = false, smtpHost = "smtp.test", smtpPort = 587, security = "StartTls", smtpUserName = "u", smtpPassword = "SuperSecret!", senderName = "ToDo"
        }), HttpStatusCode.OK);
        var raw = await _app.WithDb(db => db.EmailSettings.Select(s => s.SmtpPasswordProtected).FirstAsync());
        Assert.NotNull(raw);
        Assert.DoesNotContain("SuperSecret", raw);
        var json = await (await root.GetAsync("/api/settings/email")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("SuperSecret", json);
        Assert.Contains("\"hasPassword\":true", json);
    }

    [Fact]
    public async Task Site_settings_branding_validates_images()
    {
        var root = await _app.RootClientAsync();
        await TestApp.AssertStatus(await root.PutAsJsonAsync("/api/settings/site", new { appName = "Acme Tasks", footerText = "Acme", allowSelfRegistration = true }), HttpStatusCode.OK);
        var site = await TestApp.ReadJson(await _app.CreateClient().GetAsync("/api/settings/site"));
        Assert.Equal("Acme Tasks", site.GetProperty("appName").GetString());

        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0 };
        using (var ok = new MultipartFormDataContent { { new ByteArrayContent(png), "file", "logo.png" } })
            await TestApp.AssertStatus(await root.PostAsync("/api/settings/site/logo", ok), HttpStatusCode.OK);
        await TestApp.AssertStatus(await _app.CreateClient().GetAsync("/api/settings/site/logo"), HttpStatusCode.OK);

        using var fake = new MultipartFormDataContent { { new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes("<svg onload=alert(1)>")), "file", "logo.png" } };
        await TestApp.AssertStatus(await root.PostAsync("/api/settings/site/logo", fake), HttpStatusCode.BadRequest);
        await root.PutAsJsonAsync("/api/settings/site", new { appName = "ToDo Report", footerText = "", allowSelfRegistration = true });
    }
}
