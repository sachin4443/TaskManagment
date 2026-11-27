using System.Globalization;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;

namespace TodoReport.Api.Services;

/// <summary>RestrictToUserId limits the scope to tasks the user created/is assigned, plus tasks of teams in LedTeamIds.</summary>
public record ReportFilter(DateTime? From, DateTime? To, int? TeamId, int? UserId, int? RestrictToUserId,
    IReadOnlyList<int>? LedTeamIds = null);

public record ReportSummary(int Total, int Completed, int Pending, int InProgress, int Overdue, int Cancelled,
    int DueThisWeek, double CompletionRate, double OnTimeRate);

public record CountItem(string Key, int Count);

public record TeamReportRow(int? TeamId, string TeamName, int Members, int Total, int Completed, int Pending,
    int Overdue, double CompletionRate);

public record EmployeeReportRow(int UserId, string Name, string UserName, string? TeamName, int Total, int Completed,
    int Pending, int InProgress, int Overdue, double CompletionRate, int Workload, double AverageProgress);

public record TrendPoint(string Week, int Created, int Completed);

public record UpcomingTask(int Id, string Title, DateTime? DueDate, string Status, string Priority, string? Assignee, bool IsOverdue);

public record DashboardReport(ReportSummary Summary, List<CountItem> ByStatus, List<CountItem> ByPriority,
    List<TeamReportRow> Teams, List<EmployeeReportRow> Employees, List<TrendPoint> Trend, List<UpcomingTask> Upcoming);

public class ReportService
{
    private readonly AppDbContext _db;
    public ReportService(AppDbContext db) => _db = db;

    private record Row(int Id, string Title, TaskItemStatus Status, TaskPriority Priority, int Progress, DateTime? DueDate,
        DateTime? CompletedAt, DateTime CreatedAt, int? AssigneeId, int CreatedById, int? TeamId, int? AssigneeTeamId);

    public static int Weight(TaskPriority p) => p switch
    {
        TaskPriority.Low => 1, TaskPriority.Medium => 2, TaskPriority.High => 3, TaskPriority.Critical => 4, _ => 1
    };

    public async Task<DashboardReport> BuildAsync(ReportFilter f, DateTime nowUtc)
    {
        var q = _db.Tasks.AsNoTracking().Where(t => !t.IsArchived);
        if (f.From != null) q = q.Where(t => t.CreatedAt >= f.From);
        if (f.To != null) q = q.Where(t => t.CreatedAt < f.To);
        if (f.TeamId != null) q = q.Where(t => t.TeamId == f.TeamId || (t.TeamId == null && t.Assignee!.TeamId == f.TeamId));
        if (f.UserId != null) q = q.Where(t => t.AssigneeId == f.UserId);
        if (f.RestrictToUserId != null)
        {
            var led = f.LedTeamIds?.ToList() ?? new List<int>();
            q = q.Where(t => t.AssigneeId == f.RestrictToUserId || t.CreatedById == f.RestrictToUserId
                             || (t.TeamId != null && led.Contains(t.TeamId.Value))
                             || (t.Assignee != null && t.Assignee.TeamId != null && led.Contains(t.Assignee.TeamId.Value)));
        }

        var rows = await q.Select(t => new Row(t.Id, t.Title, t.Status, t.Priority, t.Progress, t.DueDate, t.CompletedAt,
            t.CreatedAt, t.AssigneeId, t.CreatedById, t.TeamId, t.Assignee != null ? t.Assignee.TeamId : null)).ToListAsync();

        bool IsOpen(Row r) => !TaskStatusRules.IsClosed(r.Status);
        bool IsOverdue(Row r) => IsOpen(r) && r.DueDate != null && r.DueDate < nowUtc;
        double Rate(int completed, int total) => total == 0 ? 0 : Math.Round(completed * 100.0 / total, 1);

        var completed = rows.Count(r => r.Status == TaskItemStatus.Completed);
        var cancelled = rows.Count(r => r.Status == TaskItemStatus.Cancelled);
        var completedWithDue = rows.Where(r => r.Status == TaskItemStatus.Completed && r.DueDate != null).ToList();
        var summary = new ReportSummary(
            rows.Count, completed, rows.Count(IsOpen), rows.Count(r => r.Status == TaskItemStatus.InProgress),
            rows.Count(IsOverdue), cancelled,
            rows.Count(r => IsOpen(r) && r.DueDate >= nowUtc && r.DueDate < nowUtc.AddDays(7)),
            Rate(completed, rows.Count - cancelled),
            Rate(completedWithDue.Count(r => r.CompletedAt <= r.DueDate), completedWithDue.Count));

        var byStatus = Enum.GetValues<TaskItemStatus>()
            .Select(s => new CountItem(s.ToString(), rows.Count(r => r.Status == s))).ToList();
        var byPriority = Enum.GetValues<TaskPriority>()
            .Select(p => new CountItem(p.ToString(), rows.Count(r => r.Priority == p))).ToList();

        var teams = await _db.Teams.AsNoTracking()
            .Select(t => new { t.Id, t.Name, Members = t.Members.Count(m => m.Status == UserStatus.Active) }).ToListAsync();
        var teamRows = rows.GroupBy(r => r.TeamId ?? r.AssigneeTeamId)
            .Select(g =>
            {
                var team = teams.FirstOrDefault(t => t.Id == g.Key);
                var total = g.Count();
                var done = g.Count(r => r.Status == TaskItemStatus.Completed);
                return new TeamReportRow(g.Key, team?.Name ?? "No team", team?.Members ?? 0, total, done,
                    g.Count(IsOpen), g.Count(IsOverdue), Rate(done, total - g.Count(r => r.Status == TaskItemStatus.Cancelled)));
            })
            .OrderByDescending(t => t.Total).ToList();
        if (f.TeamId == null && f.RestrictToUserId == null && f.UserId == null)
        {
            // Include teams without tasks so every team is visible on the dashboard.
            foreach (var t in teams.Where(t => teamRows.All(r => r.TeamId != t.Id)))
                teamRows.Add(new TeamReportRow(t.Id, t.Name, t.Members, 0, 0, 0, 0, 0));
        }

        var assigneeIds = rows.Where(r => r.AssigneeId != null).Select(r => r.AssigneeId!.Value).Distinct().ToList();
        var users = await _db.Users.AsNoTracking().Where(u => assigneeIds.Contains(u.Id))
            .Select(u => new { u.Id, u.Name, u.UserName, Team = u.Team != null ? u.Team.Name : null }).ToListAsync();
        var employees = rows.Where(r => r.AssigneeId != null).GroupBy(r => r.AssigneeId!.Value)
            .Select(g =>
            {
                var u = users.First(x => x.Id == g.Key);
                var total = g.Count();
                var done = g.Count(r => r.Status == TaskItemStatus.Completed);
                var open = g.Where(IsOpen).ToList();
                return new EmployeeReportRow(u.Id, u.Name, u.UserName, u.Team, total, done, open.Count,
                    g.Count(r => r.Status == TaskItemStatus.InProgress), g.Count(IsOverdue),
                    Rate(done, total - g.Count(r => r.Status == TaskItemStatus.Cancelled)),
                    open.Sum(r => Weight(r.Priority)),
                    Math.Round(open.Count == 0 ? 100 : open.Average(r => r.Progress), 1));
            })
            .OrderByDescending(e => e.Workload).ThenBy(e => e.Name).ToList();

        // Weekly trend for the last 8 weeks (ISO weeks, Monday start).
        var trend = new List<TrendPoint>();
        var monday = nowUtc.Date.AddDays(-(((int)nowUtc.DayOfWeek + 6) % 7));
        for (var i = 7; i >= 0; i--)
        {
            var start = monday.AddDays(-7 * i);
            var end = start.AddDays(7);
            trend.Add(new TrendPoint(start.ToString("dd MMM", CultureInfo.InvariantCulture),
                rows.Count(r => r.CreatedAt >= start && r.CreatedAt < end),
                rows.Count(r => r.CompletedAt >= start && r.CompletedAt < end)));
        }

        var upcomingRows = rows.Where(r => IsOpen(r) && r.DueDate != null && r.DueDate < nowUtc.AddDays(7))
            .OrderBy(r => r.DueDate).Take(10).ToList();
        var upcomingAssignees = upcomingRows.Where(r => r.AssigneeId != null).Select(r => r.AssigneeId!.Value).ToList();
        var names = await _db.Users.AsNoTracking().Where(u => upcomingAssignees.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Name);
        var upcoming = upcomingRows.Select(r => new UpcomingTask(r.Id, r.Title, r.DueDate, r.Status.ToString(),
            r.Priority.ToString(), r.AssigneeId != null ? names.GetValueOrDefault(r.AssigneeId.Value) : null, IsOverdue(r))).ToList();

        return new DashboardReport(summary, byStatus, byPriority, teamRows, employees, trend, upcoming);
    }

    public static byte[] ToExcel(DashboardReport r, string appName)
    {
        using var wb = new XLWorkbook();
        var s = wb.Worksheets.Add("Summary");
        s.Cell(1, 1).Value = $"{appName} - Performance report";
        s.Cell(1, 1).Style.Font.Bold = true;
        s.Cell(1, 1).Style.Font.FontSize = 14;
        s.Cell(2, 1).Value = $"Generated {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC";
        var items = new (string, object)[]
        {
            ("Total tasks", r.Summary.Total), ("Completed", r.Summary.Completed), ("Pending", r.Summary.Pending),
            ("In progress", r.Summary.InProgress), ("Overdue", r.Summary.Overdue), ("Cancelled", r.Summary.Cancelled),
            ("Due in next 7 days", r.Summary.DueThisWeek), ("Completion %", r.Summary.CompletionRate), ("On-time %", r.Summary.OnTimeRate)
        };
        for (var i = 0; i < items.Length; i++)
        {
            s.Cell(4 + i, 1).Value = items[i].Item1;
            s.Cell(4 + i, 2).Value = XLCellValue.FromObject(items[i].Item2);
        }
        s.Columns().AdjustToContents();

        var t = wb.Worksheets.Add("Teams");
        t.Cell(1, 1).InsertTable(r.Teams.Select(x => new
        {
            Team = x.TeamName, x.Members, x.Total, x.Completed, x.Pending, x.Overdue, CompletionPercent = x.CompletionRate
        }), "Teams");
        t.Columns().AdjustToContents();

        var e = wb.Worksheets.Add("Employees");
        e.Cell(1, 1).InsertTable(r.Employees.Select(x => new
        {
            x.Name, UserId = x.UserName, Team = x.TeamName ?? "", x.Total, x.Completed, x.Pending, x.InProgress, x.Overdue,
            CompletionPercent = x.CompletionRate, x.Workload, AverageProgress = x.AverageProgress
        }), "Employees");
        e.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
