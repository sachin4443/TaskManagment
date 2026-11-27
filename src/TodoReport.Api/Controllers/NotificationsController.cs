using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Contracts;
using TodoReport.Api.Data;
using TodoReport.Api.Infrastructure;

namespace TodoReport.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/notifications")]
public class NotificationsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly CurrentUser _current;

    public NotificationsController(AppDbContext db, CurrentUser current)
    {
        _db = db;
        _current = current;
    }

    [HttpGet]
    public async Task<object> List([FromQuery] bool unreadOnly = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var me = _current.RequiredId;
        pageSize = Math.Clamp(pageSize, 1, 100);
        page = Math.Max(1, page);
        var q = _db.Notifications.AsNoTracking().Where(n => n.UserId == me);
        if (unreadOnly) q = q.Where(n => !n.IsRead);
        var total = await q.CountAsync();
        var unread = await _db.Notifications.CountAsync(n => n.UserId == me && !n.IsRead);
        var items = await q.OrderByDescending(n => n.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(n => new NotificationDto(n.Id, n.Title, n.Message, n.Type.ToString(), n.TaskId, n.IsRead, n.CreatedAt))
            .ToListAsync();
        return new { items, total, unread, page, pageSize };
    }

    [HttpGet("unread-count")]
    public async Task<object> UnreadCount() =>
        new { unread = await _db.Notifications.CountAsync(n => n.UserId == _current.RequiredId && !n.IsRead) };

    [HttpPost("{id:int}/read")]
    public async Task<IActionResult> MarkRead(int id)
    {
        var n = await _db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == _current.RequiredId)
                ?? throw AppException.NotFound("Notification");
        n.IsRead = true;
        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllRead()
    {
        var me = _current.RequiredId;
        await _db.Notifications.Where(n => n.UserId == me && !n.IsRead).ForEachAsync(n => n.IsRead = true);
        await _db.SaveChangesAsync();
        return NoContent();
    }
}
