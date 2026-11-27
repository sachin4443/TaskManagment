using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Contracts;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;
using TodoReport.Api.Infrastructure;
using TodoReport.Api.Services;

namespace TodoReport.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/tasks")]
public class TasksController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly TaskService _tasks;
    private readonly CurrentUser _current;
    private readonly FileStorageService _files;
    private readonly AuditService _audit;

    public TasksController(AppDbContext db, TaskService tasks, CurrentUser current, FileStorageService files, AuditService audit)
    {
        _db = db;
        _tasks = tasks;
        _current = current;
        _files = files;
        _audit = audit;
    }

    private async Task<IQueryable<TaskItem>> Filter(TaskQuery q)
    {
        var me = _current.RequiredId;
        var now = DateTime.UtcNow;
        var tasks = (await _tasks.VisibleAsync()).AsNoTracking().Where(t => t.IsArchived == q.Archived);

        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim();
            var s = $"%{term.ToLower()}%";
            tasks = int.TryParse(term.TrimStart('#'), out var id)
                ? tasks.Where(t => t.Id == id || EF.Functions.Like(t.Title.ToLower(), s))
                : tasks.Where(t => EF.Functions.Like(t.Title.ToLower(), s) || (t.Description != null && EF.Functions.Like(t.Description.ToLower(), s)));
        }
        if (!string.IsNullOrWhiteSpace(q.Status))
        {
            var statuses = q.Status.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(x => Enum.TryParse<TaskItemStatus>(x, true, out var st) ? st : (TaskItemStatus?)null)
                .Where(x => x != null).Select(x => x!.Value).ToList();
            if (statuses.Count > 0) tasks = tasks.Where(t => statuses.Contains(t.Status));
        }
        if (q.Priority != null) tasks = tasks.Where(t => t.Priority == q.Priority);
        if (q.AssigneeId != null) tasks = q.AssigneeId == 0 ? tasks.Where(t => t.AssigneeId == null) : tasks.Where(t => t.AssigneeId == q.AssigneeId);
        if (q.TeamId != null) tasks = tasks.Where(t => t.TeamId == q.TeamId);
        if (q.CreatedById != null) tasks = tasks.Where(t => t.CreatedById == q.CreatedById);
        if (q.Scope == "assigned") tasks = tasks.Where(t => t.AssigneeId == me);
        else if (q.Scope == "created") tasks = tasks.Where(t => t.CreatedById == me);
        if (q.Overdue == true)
            tasks = tasks.Where(t => t.DueDate < now && t.Status != TaskItemStatus.Completed && t.Status != TaskItemStatus.Cancelled);
        if (q.DueFrom != null) { var f = TaskService.Utc(q.DueFrom); tasks = tasks.Where(t => t.DueDate >= f); }
        if (q.DueTo != null) { var to = TaskService.Utc(q.DueTo); tasks = tasks.Where(t => t.DueDate <= to); }

        return q.Sort switch
        {
            "due" => tasks.OrderBy(t => t.DueDate == null).ThenBy(t => t.DueDate),
            "-due" => tasks.OrderByDescending(t => t.DueDate),
            "created" => tasks.OrderBy(t => t.CreatedAt),
            "priority" => tasks.OrderBy(t => t.Priority == TaskPriority.Critical ? 3 : t.Priority == TaskPriority.High ? 2 : t.Priority == TaskPriority.Medium ? 1 : 0),
            "-priority" => tasks.OrderByDescending(t => t.Priority == TaskPriority.Critical ? 3 : t.Priority == TaskPriority.High ? 2 : t.Priority == TaskPriority.Medium ? 1 : 0).ThenBy(t => t.DueDate),
            "status" => tasks.OrderBy(t => t.Status),
            "title" => tasks.OrderBy(t => t.Title),
            "progress" => tasks.OrderBy(t => t.Progress),
            "updated" => tasks.OrderByDescending(t => t.UpdatedAt ?? t.CreatedAt),
            _ => tasks.OrderByDescending(t => t.CreatedAt)
        };
    }

    private static IQueryable<TaskListItem> Project(IQueryable<TaskItem> q, DateTime now) => q.Select(t => new TaskListItem(
        t.Id, t.Title, t.Priority, t.Status, t.Progress, t.DueDate, t.AssigneeId,
        t.Assignee != null ? t.Assignee.Name : null, t.TeamId, t.Team != null ? t.Team.Name : null, t.CreatedById,
        t.CreatedBy.Name, t.CreatedAt, t.UpdatedAt,
        t.DueDate < now && t.Status != TaskItemStatus.Completed && t.Status != TaskItemStatus.Cancelled,
        t.IsArchived, t.Comments.Count, t.Attachments.Count));

    [HttpGet]
    public async Task<PagedResult<TaskListItem>> List([FromQuery] TaskQuery q)
    {
        q.PageSize = Math.Clamp(q.PageSize, 1, 200);
        q.Page = Math.Max(1, q.Page);
        var tasks = await Filter(q);
        var total = await tasks.CountAsync();
        var items = await Project(tasks.Skip((q.Page - 1) * q.PageSize).Take(q.PageSize), DateTime.UtcNow).ToListAsync();
        return new PagedResult<TaskListItem>(items, total, q.Page, q.PageSize);
    }

    /// <summary>Counters for the employee panel ("My tasks").</summary>
    [HttpGet("my-summary")]
    public async Task<object> MySummary()
    {
        var me = _current.RequiredId;
        var now = DateTime.UtcNow;
        var mine = _db.Tasks.AsNoTracking().Where(t => t.AssigneeId == me && !t.IsArchived);
        var byStatus = await mine.GroupBy(t => t.Status).Select(g => new { Status = g.Key, Count = g.Count() }).ToListAsync();
        var open = mine.Where(t => t.Status != TaskItemStatus.Completed && t.Status != TaskItemStatus.Cancelled);
        return new
        {
            Total = byStatus.Sum(x => x.Count),
            Open = await open.CountAsync(),
            Overdue = await open.CountAsync(t => t.DueDate < now),
            DueSoon = await open.CountAsync(t => t.DueDate >= now && t.DueDate < now.AddDays(3)),
            Completed = byStatus.FirstOrDefault(x => x.Status == TaskItemStatus.Completed)?.Count ?? 0,
            ByStatus = Enum.GetValues<TaskItemStatus>().ToDictionary(s => s.ToString(), s => byStatus.FirstOrDefault(x => x.Status == s)?.Count ?? 0)
        };
    }

    [HttpGet("{id:int}")]
    public async Task<TaskDetailDto> Get(int id)
    {
        var t = await _tasks.GetVisibleAsync(id, tracking: false);
        var access = await _tasks.AccessAsync(t);
        var me = _current.RequiredId;
        var canDeleteAny = await _current.HasAsync(AppModules.Tasks, PermissionAction.Delete);

        var attachments = await _db.TaskAttachments.AsNoTracking().Where(a => a.TaskId == id).OrderBy(a => a.UploadedAt)
            .Select(a => new AttachmentDto(a.Id, a.FileName, a.ContentType, a.Size, a.UploadedById, a.UploadedBy.Name,
                a.UploadedAt, a.CommentId, !t.IsArchived && (canDeleteAny || a.UploadedById == me))).ToListAsync();
        var comments = await _db.TaskComments.AsNoTracking().Where(c => c.TaskId == id).OrderBy(c => c.CreatedAt)
            .Select(c => new { c.Id, c.UserId, UserName = c.User.Name, c.Body, c.IsWorkUpdate, c.ProgressSnapshot, c.CreatedAt })
            .ToListAsync();
        var history = await _db.TaskHistory.AsNoTracking().Where(h => h.TaskId == id).OrderByDescending(h => h.CreatedAt).ThenByDescending(h => h.Id)
            .Select(h => new HistoryDto(h.Id, h.Action, h.FromValue, h.ToValue, h.User != null ? h.User.Name : null, h.CreatedAt))
            .ToListAsync();

        var now = DateTime.UtcNow;
        return new TaskDetailDto(t.Id, t.Title, t.Description, t.Priority, t.Status, t.Progress, t.StartDate, t.DueDate,
            t.CompletedAt, t.AssigneeId, t.Assignee?.Name, t.TeamId, t.Team?.Name, t.CreatedById, t.CreatedBy.Name,
            t.CreatedAt, t.UpdatedAt, t.IsArchived, t.DueDate < now && !TaskStatusRules.IsClosed(t.Status),
            comments.Select(c => new CommentDto(c.Id, c.UserId, c.UserName, c.Body, c.IsWorkUpdate, c.ProgressSnapshot,
                c.CreatedAt, attachments.Where(a => a.CommentId == c.Id).ToList())).ToList(),
            attachments, history, access);
    }

    [HttpPost]
    public async Task<ActionResult<TaskDetailDto>> Create(TaskRequest req)
    {
        var task = await _tasks.CreateAsync(req);
        return CreatedAtAction(nameof(Get), new { id = task.Id }, await Get(task.Id));
    }

    [HttpPut("{id:int}")]
    public async Task<TaskDetailDto> Update(int id, TaskRequest req)
    {
        await _tasks.UpdateAsync(id, req);
        return await Get(id);
    }

    [HttpPost("{id:int}/assign")]
    public async Task<TaskDetailDto> Assign(int id, AssignRequest req)
    {
        await _tasks.AssignAsync(id, req);
        return await Get(id);
    }

    [HttpPost("{id:int}/status")]
    public async Task<TaskDetailDto> Status(int id, StatusRequest req)
    {
        await _tasks.ChangeStatusAsync(id, req);
        return await Get(id);
    }

    /// <summary>Comment or work update, optionally with attachments (multipart/form-data).</summary>
    [HttpPost("{id:int}/comments")]
    [RequestSizeLimit(260 * 1024 * 1024)]
    public async Task<TaskDetailDto> Comment(int id, [FromForm] string? body, [FromForm] bool isWorkUpdate = false,
        [FromForm] int? progress = null, [FromForm] List<IFormFile>? files = null)
    {
        files ??= new List<IFormFile>();
        if (files.Count > 10) throw new AppException("You can upload at most 10 files at a time.");
        if (body?.Length > 10000) throw new AppException("Comment is too long.");
        if (progress is < 0 or > 100) throw new AppException("Progress must be between 0 and 100.");
        await _tasks.GetVisibleAsync(id, tracking: false); // authorization before touching the disk
        foreach (var f in files) _files.ValidateAttachment(f);

        var stored = new List<StoredFile>();
        try
        {
            foreach (var f in files) stored.Add(await _files.SaveAttachmentAsync(f, HttpContext.RequestAborted));
            await _tasks.AddCommentAsync(id, body ?? "", isWorkUpdate, progress, stored);
        }
        catch
        {
            foreach (var s in stored) _files.DeleteAttachment(s.StoredName);
            throw;
        }
        if (stored.Count > 0)
            await _audit.LogAsync(AuditActions.AttachmentUploaded, "Task", id, string.Join(", ", stored.Select(s => s.OriginalName)));
        return await Get(id);
    }

    [HttpPost("{id:int}/attachments")]
    [RequestSizeLimit(260 * 1024 * 1024)]
    public Task<TaskDetailDto> Upload(int id, [FromForm] List<IFormFile> files) =>
        Comment(id, files.Count == 1 ? $"Uploaded {FileStorageService.SanitizeFileName(files[0].FileName)}" : $"Uploaded {files.Count} files", false, null, files);

    [HttpGet("{id:int}/attachments/{attachmentId:int}")]
    public async Task<IActionResult> Download(int id, int attachmentId)
    {
        await _tasks.GetVisibleAsync(id, tracking: false);
        var a = await _db.TaskAttachments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == attachmentId && x.TaskId == id)
                ?? throw AppException.NotFound("Attachment");
        var path = _files.GetAttachmentPath(a.StoredName);
        if (path is null || !System.IO.File.Exists(path)) throw AppException.NotFound("File");
        var inline = Request.Query.ContainsKey("inline") &&
                     (a.ContentType.StartsWith("image/") || a.ContentType == "application/pdf") && a.ContentType != "image/svg+xml";
        Response.Headers.ContentSecurityPolicy = "default-src 'none'; img-src 'self'; style-src 'unsafe-inline'; sandbox";
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        return inline
            ? File(stream, a.ContentType)
            : File(stream, a.ContentType, a.FileName);
    }

    [HttpDelete("{id:int}/attachments/{attachmentId:int}")]
    public async Task<IActionResult> DeleteAttachment(int id, int attachmentId)
    {
        var task = await _tasks.GetVisibleAsync(id, tracking: false);
        if (task.IsArchived) throw new AppException("Archived tasks are read-only.");
        var a = await _db.TaskAttachments.FirstOrDefaultAsync(x => x.Id == attachmentId && x.TaskId == id) ?? throw AppException.NotFound("Attachment");
        if (a.UploadedById != _current.RequiredId && !await _current.HasAsync(AppModules.Tasks, PermissionAction.Delete))
            throw AppException.Forbidden();
        _db.TaskAttachments.Remove(a);
        _db.TaskHistory.Add(new TaskHistory { TaskId = id, UserId = _current.RequiredId, Action = "Attachment removed", FromValue = a.FileName });
        await _db.SaveChangesAsync();
        _files.DeleteAttachment(a.StoredName);
        await _audit.LogAsync(AuditActions.AttachmentDeleted, "Task", id, a.FileName);
        return NoContent();
    }

    [HttpPost("{id:int}/archive")]
    public async Task<IActionResult> Archive(int id) { await _tasks.SetArchivedAsync(id, true); return NoContent(); }

    [HttpPost("{id:int}/restore")]
    public async Task<IActionResult> Restore(int id) { await _tasks.SetArchivedAsync(id, false); return NoContent(); }

    [HttpPost("archive-completed")]
    [RequirePermission(AppModules.Tasks, PermissionAction.Delete)]
    public async Task<object> ArchiveCompleted([FromQuery] int olderThanDays = 30)
    {
        var cutoff = DateTime.UtcNow.AddDays(-Math.Max(0, olderThanDays));
        var tasks = await (await _tasks.VisibleAsync())
            .Where(t => !t.IsArchived && (t.Status == TaskItemStatus.Completed || t.Status == TaskItemStatus.Cancelled)
                        && (t.CompletedAt ?? t.UpdatedAt ?? t.CreatedAt) <= cutoff).ToListAsync();
        foreach (var t in tasks) { t.IsArchived = true; t.ArchivedAt = DateTime.UtcNow; }
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.TaskArchived, "Task", null, $"Bulk archived {tasks.Count} closed task(s) older than {olderThanDays} days");
        return new { archived = tasks.Count };
    }

    /// <summary>Permanently deletes an archived task and its files.</summary>
    [HttpDelete("{id:int}")]
    [RequirePermission(AppModules.Tasks, PermissionAction.Delete)]
    public async Task<IActionResult> Delete(int id)
    {
        var task = await _tasks.GetVisibleAsync(id);
        if (!task.IsArchived) throw new AppException("Archive the task before deleting it permanently.");
        var files = await _db.TaskAttachments.Where(a => a.TaskId == id).Select(a => a.StoredName).ToListAsync();
        _db.Tasks.Remove(task);
        await _db.SaveChangesAsync();
        foreach (var f in files) _files.DeleteAttachment(f);
        await _audit.LogAsync(AuditActions.TaskDeleted, "Task", id, $"Permanently deleted \"{task.Title}\"");
        return NoContent();
    }

    [HttpGet("export")]
    [RequirePermission(AppModules.Tasks, PermissionAction.Export)]
    public async Task<IActionResult> Export([FromQuery] TaskQuery q)
    {
        var items = await Project(await Filter(q), DateTime.UtcNow).Take(50000).ToListAsync();
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Tasks");
        ws.Cell(1, 1).InsertTable(items.Select(t => new
        {
            ID = t.Id, t.Title, Status = TaskEmailModel.StatusLabel(t.Status), Priority = t.Priority.ToString(), ProgressPercent = t.Progress,
            DueDateUtc = t.DueDate, Assignee = t.AssigneeName ?? "", Team = t.TeamName ?? "", CreatedBy = t.CreatedByName,
            CreatedUtc = t.CreatedAt, Overdue = t.IsOverdue ? "Yes" : "No"
        }), "Tasks");
        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        await _audit.LogAsync("Task.Exported", "Task", null, $"Exported {items.Count} task(s)");
        return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"tasks-{DateTime.UtcNow:yyyyMMdd}.xlsx");
    }
}
