using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;
using TodoReport.Api.Infrastructure;
using TodoReport.Api.Services;

namespace TodoReport.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/reports")]
public class ReportsController : ControllerBase
{
    private readonly ReportService _reports;
    private readonly CurrentUser _current;
    private readonly TaskService _tasks;
    private readonly AppDbContext _db;
    private readonly AuditService _audit;

    public ReportsController(ReportService reports, CurrentUser current, TaskService tasks, AppDbContext db, AuditService audit)
    {
        _reports = reports;
        _current = current;
        _tasks = tasks;
        _db = db;
        _audit = audit;
    }

    private async Task<ReportFilter> BuildFilter(DateTime? from, DateTime? to, int? teamId, int? userId)
    {
        var perms = await _current.GetPermissionsAsync();
        var orgWide = perms.Has(AppModules.Reports, PermissionAction.View);
        return new ReportFilter(TaskService.Utc(from), TaskService.Utc(to), teamId, userId,
            orgWide ? null : _current.RequiredId, orgWide ? null : await _tasks.LedTeamIdsAsync());
    }

    /// <summary>
    /// Dashboard data. Users with Reports.View get organization-wide analytics; everyone else gets their own
    /// tasks plus the teams they lead.
    /// </summary>
    [HttpGet("dashboard")]
    public async Task<object> Dashboard(DateTime? from, DateTime? to, int? teamId, int? userId)
    {
        var filter = await BuildFilter(from, to, teamId, userId);
        var report = await _reports.BuildAsync(filter, DateTime.UtcNow);
        return new { scope = filter.RestrictToUserId == null ? "organization" : "personal", report };
    }

    [HttpGet("export")]
    public async Task<IActionResult> Export(DateTime? from, DateTime? to, int? teamId, int? userId)
    {
        if (!await _current.HasAsync(AppModules.Reports, PermissionAction.Export)) throw AppException.Forbidden();
        var filter = await BuildFilter(from, to, teamId, userId);
        var report = await _reports.BuildAsync(filter, DateTime.UtcNow);
        var appName = await _db.SiteSettings.Select(s => s.AppName).FirstOrDefaultAsync() ?? "ToDo Report";
        await _audit.LogAsync("Report.Exported", "Report", null, "Performance report exported");
        return File(ReportService.ToExcel(report, appName),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"performance-report-{DateTime.UtcNow:yyyyMMdd}.xlsx");
    }
}
