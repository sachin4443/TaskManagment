using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Domain;

namespace TodoReport.Tests;

public class TaskTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;
    public TaskTests(TestApp app) => _app = app;

    private async Task<(HttpClient Root, HttpClient Emp, int EmpId, HttpClient Other, int OtherId)> Setup(string prefix)
    {
        var root = await _app.RootClientAsync();
        var empId = await _app.CreateUserAsync(root, $"{prefix}emp");
        var otherId = await _app.CreateUserAsync(root, $"{prefix}other");
        return (root, await _app.LoginAsync($"{prefix}emp", "UserPass1!"), empId, await _app.LoginAsync($"{prefix}other", "UserPass1!"), otherId);
    }

    private static async Task<JsonElement> CreateTask(HttpClient client, object body)
    {
        var res = await client.PostAsJsonAsync("/api/tasks", body);
        await TestApp.AssertStatus(res, HttpStatusCode.Created);
        return await TestApp.ReadJson(res);
    }

    [Fact]
    public async Task Assigning_a_task_sets_status_notifies_and_emails_assignee()
    {
        var (root, emp, empId, _, _) = await Setup("a");
        await root.PutAsJsonAsync("/api/settings/email", new { enabled = true, smtpHost = "smtp.test", smtpPort = 25, security = "None", senderName = "ToDo", senderEmail = "noreply@example.com" });

        var task = await CreateTask(root, new { title = "Prepare report", priority = "High", assigneeId = empId, dueDate = DateTime.UtcNow.AddDays(3) });
        Assert.Equal("Assigned", task.GetProperty("status").GetString());

        var notes = await TestApp.ReadJson(await emp.GetAsync("/api/notifications"));
        Assert.Contains(notes.GetProperty("items").EnumerateArray(), n => n.GetProperty("type").GetString() == "TaskAssigned");

        for (var i = 0; i < 50 && !_app.Email.Sent.Any(e => e.To.Contains("aemp@example.com")); i++) await Task.Delay(50);
        Assert.Contains(_app.Email.Sent, e => e.To.Contains("aemp@example.com") && e.Subject.Contains("Prepare report"));
        await root.PutAsJsonAsync("/api/settings/email", new { enabled = false, senderName = "ToDo" });
    }

    [Fact]
    public async Task Employee_sees_only_own_tasks()
    {
        var (root, emp, empId, other, otherId) = await Setup("b");
        var mine = await CreateTask(root, new { title = "Mine", assigneeId = empId });
        var theirs = await CreateTask(root, new { title = "Theirs", assigneeId = otherId });

        var list = await TestApp.ReadJson(await emp.GetAsync("/api/tasks"));
        var ids = list.GetProperty("items").EnumerateArray().Select(t => t.GetProperty("id").GetInt32()).ToList();
        Assert.Contains(mine.GetProperty("id").GetInt32(), ids);
        Assert.DoesNotContain(theirs.GetProperty("id").GetInt32(), ids);
        await TestApp.AssertStatus(await emp.GetAsync($"/api/tasks/{theirs.GetProperty("id").GetInt32()}"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Assignee_can_progress_but_not_cancel_and_completion_sets_100_percent()
    {
        var (root, emp, empId, _, _) = await Setup("c");
        var id = (await CreateTask(root, new { title = "Workflow", assigneeId = empId })).GetProperty("id").GetInt32();

        var res = await emp.PostAsJsonAsync($"/api/tasks/{id}/status", new { status = "InProgress", progress = 30, note = "Started" });
        await TestApp.AssertStatus(res, HttpStatusCode.OK);
        var t = await TestApp.ReadJson(res);
        Assert.Equal(30, t.GetProperty("progress").GetInt32());
        Assert.Contains(t.GetProperty("comments").EnumerateArray(), c => c.GetProperty("isWorkUpdate").GetBoolean());

        await TestApp.AssertStatus(await emp.PostAsJsonAsync($"/api/tasks/{id}/status", new { status = "Cancelled" }), HttpStatusCode.Forbidden);

        var done = await TestApp.ReadJson(await emp.PostAsJsonAsync($"/api/tasks/{id}/status", new { status = "Completed" }));
        Assert.Equal(100, done.GetProperty("progress").GetInt32());
        Assert.NotEqual(JsonValueKind.Null, done.GetProperty("completedAt").ValueKind);

        // Creator (root) got a status notification.
        var notes = await TestApp.ReadJson(await root.GetAsync("/api/notifications?pageSize=50"));
        Assert.Contains(notes.GetProperty("items").EnumerateArray(), n => n.GetProperty("type").GetString() == "TaskUpdated");
    }

    [Fact]
    public async Task Employee_without_rights_cannot_create_reassign_or_archive()
    {
        var (root, emp, empId, _, otherId) = await Setup("d");
        await TestApp.AssertStatus(await emp.PostAsJsonAsync("/api/tasks", new { title = "Nope" }), HttpStatusCode.Forbidden);
        var id = (await CreateTask(root, new { title = "Locked", assigneeId = empId })).GetProperty("id").GetInt32();
        await TestApp.AssertStatus(await emp.PostAsJsonAsync($"/api/tasks/{id}/assign", new { assigneeId = otherId }), HttpStatusCode.Forbidden);
        await TestApp.AssertStatus(await emp.PostAsync($"/api/tasks/{id}/archive", null), HttpStatusCode.Forbidden);
        await TestApp.AssertStatus(await emp.PutAsJsonAsync($"/api/tasks/{id}", new { title = "Renamed" }), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Reassign_records_history_and_archive_flow_works()
    {
        var (root, _, empId, _, otherId) = await Setup("e");
        var id = (await CreateTask(root, new { title = "Move me", assigneeId = empId })).GetProperty("id").GetInt32();
        var re = await TestApp.ReadJson(await root.PostAsJsonAsync($"/api/tasks/{id}/assign", new { assigneeId = otherId, note = "Handover" }));
        Assert.Equal(otherId, re.GetProperty("assigneeId").GetInt32());
        Assert.Contains(re.GetProperty("history").EnumerateArray(), h => h.GetProperty("action").GetString() == "Reassigned");

        await TestApp.AssertStatus(await root.DeleteAsync($"/api/tasks/{id}"), HttpStatusCode.BadRequest); // must archive first
        await TestApp.AssertStatus(await root.PostAsync($"/api/tasks/{id}/archive", null), HttpStatusCode.NoContent);
        var active = await TestApp.ReadJson(await root.GetAsync("/api/tasks?pageSize=200"));
        Assert.DoesNotContain(active.GetProperty("items").EnumerateArray(), t => t.GetProperty("id").GetInt32() == id);
        var archived = await TestApp.ReadJson(await root.GetAsync("/api/tasks?archived=true&pageSize=200"));
        Assert.Contains(archived.GetProperty("items").EnumerateArray(), t => t.GetProperty("id").GetInt32() == id);
        await TestApp.AssertStatus(await root.DeleteAsync($"/api/tasks/{id}"), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Due_date_before_start_is_rejected()
    {
        var root = await _app.RootClientAsync();
        var res = await root.PostAsJsonAsync("/api/tasks", new { title = "Bad dates", startDate = DateTime.UtcNow.AddDays(2), dueDate = DateTime.UtcNow });
        await TestApp.AssertStatus(res, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Work_update_with_attachments_can_be_downloaded_and_dangerous_files_rejected()
    {
        var (root, emp, empId, other, _) = await Setup("f");
        var id = (await CreateTask(root, new { title = "Files", assigneeId = empId })).GetProperty("id").GetInt32();

        using var form = new MultipartFormDataContent
        {
            { new StringContent("Here is my report"), "body" },
            { new StringContent("true"), "isWorkUpdate" },
            { new StringContent("50"), "progress" },
        };
        var pdf = new ByteArrayContent(Encoding.UTF8.GetBytes("%PDF-1.4 fake"));
        pdf.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(pdf, "files", "../../report.pdf");
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes("a,b\n1,2")), "files", "data.csv");
        var res = await emp.PostAsync($"/api/tasks/{id}/comments", form);
        await TestApp.AssertStatus(res, HttpStatusCode.OK);
        var t = await TestApp.ReadJson(res);
        Assert.Equal(50, t.GetProperty("progress").GetInt32());
        Assert.Equal("InProgress", t.GetProperty("status").GetString());
        var attachments = t.GetProperty("attachments").EnumerateArray().ToList();
        Assert.Equal(2, attachments.Count);
        Assert.Equal("report.pdf", attachments[0].GetProperty("fileName").GetString()); // path stripped

        var attId = attachments[0].GetProperty("id").GetInt32();
        var dl = await root.GetAsync($"/api/tasks/{id}/attachments/{attId}");
        await TestApp.AssertStatus(dl, HttpStatusCode.OK);
        Assert.Equal("%PDF-1.4 fake", await dl.Content.ReadAsStringAsync());
        Assert.Equal("attachment", dl.Content.Headers.ContentDisposition?.DispositionType);

        // Other employees cannot download files of tasks they cannot see.
        await TestApp.AssertStatus(await other.GetAsync($"/api/tasks/{id}/attachments/{attId}"), HttpStatusCode.NotFound);

        using var evil = new MultipartFormDataContent { { new StringContent("x"), "body" } };
        evil.Add(new ByteArrayContent(new byte[] { 0x4D, 0x5A }), "files", "tool.exe");
        await TestApp.AssertStatus(await emp.PostAsync($"/api/tasks/{id}/comments", evil), HttpStatusCode.BadRequest);
        var count = await _app.WithDb(db => db.TaskAttachments.CountAsync(a => a.TaskId == id));
        Assert.Equal(2, count);
    }

    [Fact]
    public async Task Team_lead_sees_team_tasks_and_assigns_only_within_team()
    {
        var root = await _app.RootClientAsync();
        var team = await TestApp.ReadJson(await root.PostAsJsonAsync("/api/teams", new { name = "Team G" }));
        var teamId = team.GetProperty("id").GetInt32();
        var leadId = await _app.CreateUserAsync(root, "glead", SystemRoles.TeamLead, teamId);
        var memberId = await _app.CreateUserAsync(root, "gmember", SystemRoles.Employee, teamId);
        var outsiderId = await _app.CreateUserAsync(root, "goutsider");
        await TestApp.AssertStatus(await root.PutAsJsonAsync($"/api/teams/{teamId}", new { name = "Team G", leadId, isActive = true }), HttpStatusCode.OK);
        var lead = await _app.LoginAsync("glead", "UserPass1!");

        var memberTask = await CreateTask(root, new { title = "Member work", assigneeId = memberId });
        await TestApp.AssertStatus(await lead.GetAsync($"/api/tasks/{memberTask.GetProperty("id").GetInt32()}"), HttpStatusCode.OK);

        await CreateTask(lead, new { title = "Lead assigns", assigneeId = memberId });
        await TestApp.AssertStatus(await lead.PostAsJsonAsync("/api/tasks", new { title = "Outside", assigneeId = outsiderId }), HttpStatusCode.Forbidden);

        var dash = await TestApp.ReadJson(await lead.GetAsync("/api/reports/dashboard"));
        Assert.Equal("personal", dash.GetProperty("scope").GetString());
        Assert.True(dash.GetProperty("report").GetProperty("summary").GetProperty("total").GetInt32() >= 2);
    }

    [Fact]
    public async Task Dashboard_reports_completion_and_overdue()
    {
        using var app = new TestApp();
        var root = await app.RootClientAsync();
        var empId = await app.CreateUserAsync(root, "rep1");
        var a = await CreateTask(root, new { title = "Done", assigneeId = empId });
        await CreateTask(root, new { title = "Late", assigneeId = empId, dueDate = DateTime.UtcNow.AddDays(-1) });
        await root.PostAsJsonAsync($"/api/tasks/{a.GetProperty("id").GetInt32()}/status", new { status = "Completed" });

        var dash = await TestApp.ReadJson(await root.GetAsync("/api/reports/dashboard"));
        Assert.Equal("organization", dash.GetProperty("scope").GetString());
        var s = dash.GetProperty("report").GetProperty("summary");
        Assert.Equal(2, s.GetProperty("total").GetInt32());
        Assert.Equal(1, s.GetProperty("completed").GetInt32());
        Assert.Equal(1, s.GetProperty("overdue").GetInt32());
        Assert.Equal(50, s.GetProperty("completionRate").GetDouble());
        var emp = dash.GetProperty("report").GetProperty("employees")[0];
        Assert.Equal(2, emp.GetProperty("workload").GetInt32()); // one open Medium task

        var export = await root.GetAsync("/api/reports/export");
        await TestApp.AssertStatus(export, HttpStatusCode.OK);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", export.Content.Headers.ContentType?.MediaType);
    }
}
