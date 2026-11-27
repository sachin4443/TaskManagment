using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;

namespace TodoReport.Tests;

public class ImportTests : IClassFixture<TestApp>
{
    private readonly TestApp _app;
    public ImportTests(TestApp app) => _app = app;

    private static byte[] Workbook(params string[][] rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Users");
        var headers = new[] { "User ID", "Name", "Email", "Mobile", "Team", "Role" };
        for (var c = 0; c < headers.Length; c++) ws.Cell(1, c + 1).Value = headers[c];
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++) ws.Cell(r + 2, c + 1).Value = rows[r][c];
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static MultipartFormDataContent Form(byte[] file, bool createTeams = false, string name = "users.xlsx")
    {
        var content = new ByteArrayContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        return new MultipartFormDataContent
        {
            { content, "file", name },
            { new StringContent(createTeams.ToString()), "createMissingTeams" },
            { new StringContent("false"), "sendWelcomeEmails" },
        };
    }

    [Fact]
    public async Task Preview_reports_row_errors_and_commit_imports_only_valid_rows()
    {
        var root = await _app.RootClientAsync();
        await root.PostAsJsonAsync("/api/teams", new { name = "Sales" });
        var file = Workbook(
            new[] { "imp.alice", "Alice", "alice@example.com", "+91 9876543210", "sales", "" },
            new[] { "imp.bob", "Bob", "not-an-email", "", "", "" },
            new[] { "imp.alice", "Alice Again", "alice2@example.com", "", "", "" },
            new[] { "imp.carol", "Carol", "carol@example.com", "", "Unknown Team", "" },
            new[] { "imp.dave", "Dave", "dave@example.com", "", "", "No Such Role" },
            new[] { "imp.erin", "Erin", "erin@example.com", "12", "", "Employee" },
            new[] { "imp.frank", "Frank", "frank@example.com", "", "", "Team Lead" });

        var preview = await TestApp.ReadJson(await root.PostAsync("/api/users/import/preview", Form(file)));
        Assert.Equal(7, preview.GetProperty("totalRows").GetInt32());
        Assert.Equal(2, preview.GetProperty("validRows").GetInt32());
        var rows = preview.GetProperty("rows").EnumerateArray().ToList();
        string Errors(int i) => string.Join(" ", rows[i].GetProperty("errors").EnumerateArray().Select(e => e.GetString()));
        Assert.Contains("Email is not valid", Errors(1));
        Assert.Contains("Duplicate User ID", Errors(2));
        Assert.Contains("does not exist", Errors(3));
        Assert.Contains("Role 'No Such Role' does not exist", Errors(4));
        Assert.Contains("Mobile", Errors(5));

        var report = await root.PostAsync("/api/users/import/error-report", Form(file));
        await TestApp.AssertStatus(report, HttpStatusCode.OK);

        var commit = await TestApp.ReadJson(await root.PostAsync("/api/users/import/commit", Form(file)));
        Assert.Equal(2, commit.GetProperty("created").GetInt32());
        var alice = await _app.WithDb(db => db.Users.Include(u => u.Team).FirstAsync(u => u.UserName == "imp.alice"));
        Assert.Equal("Sales", alice.Team!.Name);
        Assert.Equal(TodoReport.Api.Domain.UserStatus.Active, alice.Status);

        // Re-importing the same file now flags existing users.
        var again = await TestApp.ReadJson(await root.PostAsync("/api/users/import/preview", Form(file)));
        Assert.Equal(0, again.GetProperty("validRows").GetInt32());
    }

    [Fact]
    public async Task Missing_teams_can_be_created_on_import()
    {
        var root = await _app.RootClientAsync();
        var file = Workbook(new[] { "imp.zed", "Zed", "zed@example.com", "", "Brand New Team", "" });
        var commit = await TestApp.ReadJson(await root.PostAsync("/api/users/import/commit", Form(file, createTeams: true)));
        Assert.Equal(1, commit.GetProperty("created").GetInt32());
        Assert.True(await _app.WithDb(db => db.Teams.AnyAsync(t => t.Name == "Brand New Team")));
    }

    [Fact]
    public async Task Invalid_files_are_rejected()
    {
        var root = await _app.RootClientAsync();
        await TestApp.AssertStatus(await root.PostAsync("/api/users/import/preview", Form(new byte[] { 1, 2, 3 }, name: "users.csv")), HttpStatusCode.BadRequest);
        var garbage = await TestApp.ReadJson(await root.PostAsync("/api/users/import/preview", Form(new byte[] { 1, 2, 3 })));
        Assert.NotEmpty(garbage.GetProperty("fileErrors").EnumerateArray());

        using var wb = new XLWorkbook();
        wb.Worksheets.Add("x").Cell(1, 1).Value = "Something";
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        var noCols = await TestApp.ReadJson(await root.PostAsync("/api/users/import/preview", Form(ms.ToArray())));
        Assert.Contains(noCols.GetProperty("fileErrors").EnumerateArray(), e => e.GetString()!.Contains("User ID"));
    }

    [Fact]
    public async Task Template_download_is_a_workbook()
    {
        var root = await _app.RootClientAsync();
        var res = await root.GetAsync("/api/users/import/template");
        await TestApp.AssertStatus(res, HttpStatusCode.OK);
        using var wb = new XLWorkbook(await res.Content.ReadAsStreamAsync());
        Assert.Equal("User ID", wb.Worksheet(1).Cell(1, 1).GetString());
    }
}
