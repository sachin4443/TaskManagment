using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Contracts;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;
using TodoReport.Api.Infrastructure;

namespace TodoReport.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/audit-logs")]
public class AuditLogsController : ControllerBase
{
    private readonly AppDbContext _db;
    public AuditLogsController(AppDbContext db) => _db = db;

    public class AuditQuery
    {
        public string? Search { get; set; }
        public string? Action { get; set; }
        public string? EntityType { get; set; }
        public string? EntityId { get; set; }
        public int? UserId { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 50;
    }

    private IQueryable<AuditLog> Filter(AuditQuery q)
    {
        var logs = _db.AuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = $"%{q.Search.Trim().ToLower()}%";
            logs = logs.Where(l => EF.Functions.Like(l.Action.ToLower(), s) || (l.Details != null && EF.Functions.Like(l.Details.ToLower(), s))
                                   || (l.UserName != null && EF.Functions.Like(l.UserName.ToLower(), s)));
        }
        if (!string.IsNullOrWhiteSpace(q.Action)) logs = logs.Where(l => l.Action.StartsWith(q.Action));
        if (!string.IsNullOrWhiteSpace(q.EntityType)) logs = logs.Where(l => l.EntityType == q.EntityType);
        if (!string.IsNullOrWhiteSpace(q.EntityId)) logs = logs.Where(l => l.EntityId == q.EntityId);
        if (q.UserId != null) logs = logs.Where(l => l.UserId == q.UserId);
        if (q.From != null) { var f = DateTime.SpecifyKind(q.From.Value, DateTimeKind.Utc); logs = logs.Where(l => l.CreatedAt >= f); }
        if (q.To != null) { var t = DateTime.SpecifyKind(q.To.Value, DateTimeKind.Utc); logs = logs.Where(l => l.CreatedAt <= t); }
        return logs.OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id);
    }

    [HttpGet]
    [RequirePermission(AppModules.AuditLogs, PermissionAction.View)]
    public async Task<PagedResult<AuditLogDto>> List([FromQuery] AuditQuery q)
    {
        q.PageSize = Math.Clamp(q.PageSize, 1, 200);
        q.Page = Math.Max(1, q.Page);
        var logs = Filter(q);
        var total = await logs.CountAsync();
        var items = await logs.Skip((q.Page - 1) * q.PageSize).Take(q.PageSize)
            .Select(l => new AuditLogDto(l.Id, l.UserId, l.UserName, l.Action, l.EntityType, l.EntityId, l.Details, l.IpAddress, l.CreatedAt))
            .ToListAsync();
        return new PagedResult<AuditLogDto>(items, total, q.Page, q.PageSize);
    }

    [HttpGet("entity-types")]
    [RequirePermission(AppModules.AuditLogs, PermissionAction.View)]
    public async Task<List<string>> EntityTypes() =>
        await _db.AuditLogs.Select(l => l.EntityType).Distinct().OrderBy(x => x).ToListAsync();

    [HttpGet("export")]
    [RequirePermission(AppModules.AuditLogs, PermissionAction.Export)]
    public async Task<IActionResult> Export([FromQuery] AuditQuery q)
    {
        var logs = await Filter(q).Take(100000).ToListAsync();
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Audit log");
        ws.Cell(1, 1).InsertTable(logs.Select(l => new
        {
            TimeUtc = l.CreatedAt, User = l.UserName ?? "", l.Action, Entity = l.EntityType, EntityId = l.EntityId ?? "",
            Details = l.Details ?? "", IP = l.IpAddress ?? ""
        }), "Audit");
        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"audit-log-{DateTime.UtcNow:yyyyMMdd}.xlsx");
    }
}
