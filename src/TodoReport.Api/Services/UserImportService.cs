using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;
using TodoReport.Api.Infrastructure;
using TodoReport.Api.Services.Email;

namespace TodoReport.Api.Services;

public class ImportRow
{
    public int RowNumber { get; set; }
    public string UserName { get; set; } = "";
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Mobile { get; set; }
    public string? Team { get; set; }
    public string? Role { get; set; }
    public List<string> Errors { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public bool IsValid => Errors.Count == 0;

    internal int? TeamId { get; set; }
    internal int? RoleId { get; set; }
}

public class ImportPreview
{
    public int TotalRows { get; set; }
    public int ValidRows { get; set; }
    public int InvalidRows { get; set; }
    public List<ImportRow> Rows { get; set; } = new();
    public List<string> FileErrors { get; set; } = new();
}

public partial class UserImportService
{
    public static readonly string[] Columns = { "User ID", "Name", "Email", "Mobile", "Team", "Role" };
    public const int MaxRows = 5000;

    [GeneratedRegex(@"^[A-Za-z0-9._-]{3,64}$")] public static partial Regex UserNameRegex();
    [GeneratedRegex(@"^\+?[0-9][0-9 \-]{6,19}$")] public static partial Regex MobileRegex();

    private readonly AppDbContext _db;
    public UserImportService(AppDbContext db) => _db = db;

    public async Task<ImportPreview> ParseAndValidateAsync(Stream xlsx, bool createMissingTeams,
        Func<Role, Task<bool>> canAssignRole)
    {
        var preview = new ImportPreview();
        XLWorkbook wb;
        try { wb = new XLWorkbook(xlsx); }
        catch (Exception)
        {
            preview.FileErrors.Add("The file could not be read. Please upload a valid .xlsx workbook.");
            return preview;
        }

        using (wb)
        {
            var ws = wb.Worksheets.FirstOrDefault();
            if (ws is null) { preview.FileErrors.Add("The workbook has no worksheets."); return preview; }

            var headerRow = ws.FirstRowUsed();
            if (headerRow is null) { preview.FileErrors.Add("The worksheet is empty."); return preview; }

            var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var cell in headerRow.CellsUsed())
            {
                var h = cell.GetString().Trim().Replace("*", "");
                if (h.Equals("UserId", StringComparison.OrdinalIgnoreCase) || h.Equals("Username", StringComparison.OrdinalIgnoreCase)) h = "User ID";
                if (h.Equals("Phone", StringComparison.OrdinalIgnoreCase) || h.Equals("Mobile No", StringComparison.OrdinalIgnoreCase)) h = "Mobile";
                map.TryAdd(h, cell.Address.ColumnNumber);
            }
            foreach (var required in new[] { "User ID", "Name", "Email" })
                if (!map.ContainsKey(required)) preview.FileErrors.Add($"Missing required column '{required}'.");
            if (preview.FileErrors.Count > 0) return preview;

            string Get(IXLRow r, string col) => map.TryGetValue(col, out var c) ? r.Cell(c).GetFormattedString().Trim() : "";

            var lastRow = ws.LastRowUsed()!.RowNumber();
            for (var i = headerRow.RowNumber() + 1; i <= lastRow; i++)
            {
                var r = ws.Row(i);
                if (r.CellsUsed().All(c => string.IsNullOrWhiteSpace(c.GetFormattedString()))) continue;
                if (preview.Rows.Count >= MaxRows)
                {
                    preview.FileErrors.Add($"Only the first {MaxRows} rows are processed.");
                    break;
                }
                preview.Rows.Add(new ImportRow
                {
                    RowNumber = i,
                    UserName = Get(r, "User ID"),
                    Name = Get(r, "Name"),
                    Email = Get(r, "Email"),
                    Mobile = NullIfEmpty(Get(r, "Mobile")),
                    Team = NullIfEmpty(Get(r, "Team")),
                    Role = NullIfEmpty(Get(r, "Role")),
                });
            }
        }

        if (preview.Rows.Count == 0 && preview.FileErrors.Count == 0)
            preview.FileErrors.Add("No data rows found below the header row.");

        await ValidateAsync(preview.Rows, createMissingTeams, canAssignRole);
        preview.TotalRows = preview.Rows.Count;
        preview.ValidRows = preview.Rows.Count(r => r.IsValid);
        preview.InvalidRows = preview.TotalRows - preview.ValidRows;
        return preview;
    }

    private async Task ValidateAsync(List<ImportRow> rows, bool createMissingTeams, Func<Role, Task<bool>> canAssignRole)
    {
        var teams = await _db.Teams.AsNoTracking().ToListAsync();
        var roles = await _db.Roles.AsNoTracking().ToListAsync();
        var userNames = rows.Select(r => r.UserName.ToLowerInvariant()).ToList();
        var emails = rows.Select(r => r.Email.ToLowerInvariant()).ToList();
        var existingUserNames = (await _db.Users.Where(u => userNames.Contains(u.UserName)).Select(u => u.UserName).ToListAsync()).ToHashSet();
        var existingEmails = (await _db.Users.Where(u => emails.Contains(u.Email)).Select(u => u.Email).ToListAsync()).ToHashSet();
        var defaultRole = roles.FirstOrDefault(r => r.Name == SystemRoles.Employee);
        var roleCheck = new Dictionary<int, bool>();

        var seenUserNames = new HashSet<string>();
        var seenEmails = new HashSet<string>();

        foreach (var row in rows)
        {
            var un = row.UserName.ToLowerInvariant();
            var em = row.Email.ToLowerInvariant();

            if (string.IsNullOrWhiteSpace(row.UserName)) row.Errors.Add("User ID is required.");
            else if (!UserNameRegex().IsMatch(row.UserName)) row.Errors.Add("User ID must be 3-64 characters (letters, digits, . _ -).");
            else if (existingUserNames.Contains(un)) row.Errors.Add("User ID already exists.");
            else if (!seenUserNames.Add(un)) row.Errors.Add("Duplicate User ID in file.");

            if (string.IsNullOrWhiteSpace(row.Name)) row.Errors.Add("Name is required.");
            else if (row.Name.Length > 150) row.Errors.Add("Name must be at most 150 characters.");

            if (string.IsNullOrWhiteSpace(row.Email)) row.Errors.Add("Email is required.");
            else if (!EmailService.IsValidEmail(row.Email)) row.Errors.Add("Email is not valid.");
            else if (existingEmails.Contains(em)) row.Errors.Add("Email already exists.");
            else if (!seenEmails.Add(em)) row.Errors.Add("Duplicate email in file.");

            if (row.Mobile != null && !MobileRegex().IsMatch(row.Mobile)) row.Errors.Add("Mobile number is not valid.");

            if (row.Team != null)
            {
                var team = teams.FirstOrDefault(t => t.Name.Equals(row.Team, StringComparison.OrdinalIgnoreCase));
                if (team != null) row.TeamId = team.Id;
                else if (createMissingTeams) row.Warnings.Add($"Team '{row.Team}' will be created.");
                else row.Errors.Add($"Team '{row.Team}' does not exist.");
            }

            var role = row.Role is null ? defaultRole : roles.FirstOrDefault(r => r.Name.Equals(row.Role, StringComparison.OrdinalIgnoreCase));
            if (role is null) row.Errors.Add($"Role '{row.Role}' does not exist.");
            else
            {
                if (!roleCheck.TryGetValue(role.Id, out var allowed))
                    roleCheck[role.Id] = allowed = await canAssignRole(role);
                if (!allowed) row.Errors.Add($"You are not allowed to assign the role '{role.Name}'.");
                else { row.RoleId = role.Id; row.Role = role.Name; }
            }
        }
    }

    /// <summary>Creates users for all valid rows. Returns the created users (status Active, random password).</summary>
    public async Task<List<User>> ImportAsync(ImportPreview preview, PasswordService passwords, int actorId)
    {
        var created = new List<User>();
        var newTeams = new Dictionary<string, Team>(StringComparer.OrdinalIgnoreCase);
        await using var tx = _db.Database.IsRelational() ? await _db.Database.BeginTransactionAsync() : null;

        foreach (var row in preview.Rows.Where(r => r.IsValid))
        {
            int? teamId = row.TeamId;
            Team? team = null;
            if (teamId is null && row.Team != null)
            {
                if (!newTeams.TryGetValue(row.Team, out team))
                {
                    team = new Team { Name = row.Team.Trim() };
                    _db.Teams.Add(team);
                    newTeams[row.Team] = team;
                }
            }

            var user = new User
            {
                UserName = row.UserName.Trim().ToLowerInvariant(),
                Name = row.Name.Trim(),
                Email = row.Email.Trim().ToLowerInvariant(),
                Mobile = row.Mobile,
                TeamId = teamId,
                Team = team,
                RoleId = row.RoleId!.Value,
                Status = UserStatus.Active,
                ApprovedById = actorId,
                ApprovedAt = DateTime.UtcNow,
            };
            user.PasswordHash = passwords.Hash(user, PasswordService.GenerateRandom());
            _db.Users.Add(user);
            created.Add(user);
        }

        await _db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();
        return created;
    }

    public async Task<byte[]> BuildTemplateAsync()
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Users");
        for (var i = 0; i < Columns.Length; i++)
        {
            var c = ws.Cell(1, i + 1);
            c.Value = Columns[i];
            c.Style.Font.Bold = true;
            c.Style.Fill.BackgroundColor = XLColor.FromHtml("#DBEAFE");
        }
        var team = await _db.Teams.Select(t => t.Name).FirstOrDefaultAsync();
        ws.Cell(2, 1).Value = "jdoe";
        ws.Cell(2, 2).Value = "John Doe";
        ws.Cell(2, 3).Value = "john.doe@example.com";
        ws.Cell(2, 4).Value = "+91 9876543210";
        ws.Cell(2, 5).Value = team ?? "";
        ws.Cell(2, 6).Value = SystemRoles.Employee;
        ws.Columns().AdjustToContents();

        var lists = wb.Worksheets.Add("Valid values");
        lists.Cell(1, 1).Value = "Teams";
        lists.Cell(1, 2).Value = "Roles";
        lists.Row(1).Style.Font.Bold = true;
        var teams = await _db.Teams.Where(t => t.IsActive).OrderBy(t => t.Name).Select(t => t.Name).ToListAsync();
        var roles = await _db.Roles.OrderBy(r => r.Name).Select(r => r.Name).ToListAsync();
        for (var i = 0; i < teams.Count; i++) lists.Cell(i + 2, 1).Value = teams[i];
        for (var i = 0; i < roles.Count; i++) lists.Cell(i + 2, 2).Value = roles[i];
        lists.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public static byte[] BuildErrorReport(ImportPreview preview)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Import results");
        var headers = new[] { "Row" }.Concat(Columns).Concat(new[] { "Result", "Errors" }).ToArray();
        for (var i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        ws.Row(1).Style.Font.Bold = true;
        var r = 2;
        foreach (var row in preview.Rows)
        {
            ws.Cell(r, 1).Value = row.RowNumber;
            ws.Cell(r, 2).Value = row.UserName;
            ws.Cell(r, 3).Value = row.Name;
            ws.Cell(r, 4).Value = row.Email;
            ws.Cell(r, 5).Value = row.Mobile ?? "";
            ws.Cell(r, 6).Value = row.Team ?? "";
            ws.Cell(r, 7).Value = row.Role ?? "";
            ws.Cell(r, 8).Value = row.IsValid ? "Valid" : "Invalid";
            ws.Cell(r, 9).Value = string.Join("; ", row.Errors.Concat(row.Warnings));
            if (!row.IsValid) ws.Row(r).Style.Fill.BackgroundColor = XLColor.FromHtml("#FEE2E2");
            r++;
        }
        foreach (var e in preview.FileErrors) { ws.Cell(r++, 1).Value = e; }
        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static string? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
