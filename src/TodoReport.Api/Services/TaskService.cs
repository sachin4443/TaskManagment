using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TodoReport.Api.Contracts;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;
using TodoReport.Api.Infrastructure;
using TodoReport.Api.Services.Email;

namespace TodoReport.Api.Services;

/// <summary>Task business rules: visibility, permissions per task, state transitions, notifications.</summary>
public class TaskService
{
    private static readonly TaskItemStatus[] AssigneeStatuses =
        { TaskItemStatus.InProgress, TaskItemStatus.OnHold, TaskItemStatus.InReview, TaskItemStatus.Completed };

    private readonly AppDbContext _db;
    private readonly CurrentUser _current;
    private readonly NotificationService _notifications;
    private readonly EmailService _email;
    private readonly AuditService _audit;
    private readonly AppOptions _app;
    private List<int>? _ledTeams;

    public TaskService(AppDbContext db, CurrentUser current, NotificationService notifications, EmailService email,
        AuditService audit, IOptions<AppOptions> app)
    {
        _db = db;
        _current = current;
        _notifications = notifications;
        _email = email;
        _audit = audit;
        _app = app.Value;
    }

    public async Task<List<int>> LedTeamIdsAsync()
    {
        if (_ledTeams != null) return _ledTeams;
        var me = _current.RequiredId;
        return _ledTeams = await _db.Teams.Where(t => t.LeadId == me).Select(t => t.Id).ToListAsync();
    }

    /// <summary>Tasks the current user may see.</summary>
    public async Task<IQueryable<TaskItem>> VisibleAsync()
    {
        var me = _current.RequiredId;
        var perms = await _current.GetPermissionsAsync();
        var q = _db.Tasks.AsQueryable();
        if (perms.Has(AppModules.Tasks, PermissionAction.View)) return q;
        var led = await LedTeamIdsAsync();
        return q.Where(t => t.AssigneeId == me || t.CreatedById == me
                            || (t.TeamId != null && led.Contains(t.TeamId.Value))
                            || (t.Assignee != null && t.Assignee.TeamId != null && led.Contains(t.Assignee.TeamId.Value)));
    }

    public async Task<TaskItem> GetVisibleAsync(int id, bool tracking = true)
    {
        var q = await VisibleAsync();
        if (!tracking) q = q.AsNoTracking();
        return await q.Include(t => t.Assignee).Include(t => t.CreatedBy).Include(t => t.Team)
                   .FirstOrDefaultAsync(t => t.Id == id)
               ?? throw AppException.NotFound("Task");
    }

    public async Task<TaskAccessDto> AccessAsync(TaskItem t)
    {
        var me = _current.RequiredId;
        var perms = await _current.GetPermissionsAsync();
        var creator = t.CreatedById == me;
        var assignee = t.AssigneeId == me;
        var canEdit = !t.IsArchived && (perms.Has(AppModules.Tasks, PermissionAction.Edit) || creator);
        var canApprove = perms.Has(AppModules.Tasks, PermissionAction.Approve);
        var canAssign = !t.IsArchived && perms.Has(AppModules.Tasks, PermissionAction.Assign);
        var canStatus = !t.IsArchived && (assignee || canEdit || canApprove);
        var allowed = !canStatus ? new List<TaskItemStatus>()
            : canEdit || canApprove ? Enum.GetValues<TaskItemStatus>().ToList()
            : AssigneeStatuses.Append(t.Status).Distinct().ToList();
        var canDelete = perms.Has(AppModules.Tasks, PermissionAction.Delete);
        return new TaskAccessDto(canEdit, canAssign, canStatus, canDelete, canDelete && t.IsArchived, !t.IsArchived,
            allowed.OrderBy(s => s).ToList());
    }

    private async Task<User> ValidateAssigneeAsync(int assigneeId)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == assigneeId)
                   ?? throw new AppException("Assignee does not exist.");
        if (user.Status != UserStatus.Active) throw new AppException("Tasks can only be assigned to active users.");
        var perms = await _current.GetPermissionsAsync();
        if (!perms.Has(AppModules.Tasks, PermissionAction.View) && assigneeId != _current.RequiredId)
        {
            var led = await LedTeamIdsAsync();
            if (user.TeamId is null || !led.Contains(user.TeamId.Value))
                throw AppException.Forbidden("You can only assign tasks to members of teams you lead.");
        }
        return user;
    }

    private async Task ValidateTeamAsync(int? teamId)
    {
        if (teamId is null) return;
        if (!await _db.Teams.AnyAsync(t => t.Id == teamId)) throw new AppException("Team does not exist.");
        var perms = await _current.GetPermissionsAsync();
        if (!perms.Has(AppModules.Tasks, PermissionAction.View) && !(await LedTeamIdsAsync()).Contains(teamId.Value))
        {
            var me = await _current.GetRequiredAsync();
            if (me.TeamId != teamId) throw AppException.Forbidden("You cannot create tasks for that team.");
        }
    }

    private static void ValidateDates(DateTime? start, DateTime? due)
    {
        if (start != null && due != null && due < start) throw new AppException("Due date cannot be before the start date.");
    }

    public static DateTime? Utc(DateTime? d) => d is null ? null
        : d.Value.Kind switch
        {
            DateTimeKind.Utc => d,
            DateTimeKind.Local => d.Value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(d.Value, DateTimeKind.Utc)
        };

    public async Task<TaskItem> CreateAsync(TaskRequest req)
    {
        await _current.EnsureAsync(AppModules.Tasks, PermissionAction.Add);
        var me = await _current.GetRequiredAsync();
        var perms = await _current.GetPermissionsAsync();
        req.StartDate = Utc(req.StartDate);
        req.DueDate = Utc(req.DueDate);
        ValidateDates(req.StartDate, req.DueDate);

        User? assignee = null;
        if (req.AssigneeId != null)
        {
            if (req.AssigneeId != me.Id && !perms.Has(AppModules.Tasks, PermissionAction.Assign))
                throw AppException.Forbidden("You need 'Assign' permission to assign tasks to other users.");
            assignee = await ValidateAssigneeAsync(req.AssigneeId.Value);
        }
        var teamId = req.TeamId ?? assignee?.TeamId;
        await ValidateTeamAsync(req.TeamId);

        var task = new TaskItem
        {
            Title = req.Title.Trim(),
            Description = req.Description,
            Priority = req.Priority,
            StartDate = req.StartDate,
            DueDate = req.DueDate,
            AssigneeId = assignee?.Id,
            TeamId = teamId,
            CreatedById = me.Id,
            Status = assignee != null ? TaskItemStatus.Assigned : TaskItemStatus.New,
            CreatedAt = DateTime.UtcNow
        };
        task.History.Add(new TaskHistory { UserId = me.Id, Action = "Created", ToValue = task.Title });
        if (assignee != null)
            task.History.Add(new TaskHistory { UserId = me.Id, Action = "Assigned", ToValue = assignee.Name });
        _db.Tasks.Add(task);
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.TaskCreated, "Task", task.Id, $"Created task \"{task.Title}\"" +
                                                                         (assignee != null ? $" assigned to {assignee.UserName}" : ""));
        if (assignee != null && assignee.Id != me.Id) await NotifyAssignedAsync(task, assignee, me);
        return task;
    }

    public async Task<TaskItem> UpdateAsync(int id, TaskRequest req)
    {
        var task = await GetVisibleAsync(id);
        var access = await AccessAsync(task);
        if (!access.CanEdit) throw AppException.Forbidden();
        var me = await _current.GetRequiredAsync();
        req.StartDate = Utc(req.StartDate);
        req.DueDate = Utc(req.DueDate);
        ValidateDates(req.StartDate, req.DueDate);
        if (req.TeamId != task.TeamId) await ValidateTeamAsync(req.TeamId);

        var changes = new List<string>();
        void Track(string field, string? from, string? to)
        {
            if (from == to) return;
            changes.Add(field);
            task.History.Add(new TaskHistory { UserId = me.Id, Action = $"{field} changed", FromValue = Cut(from), ToValue = Cut(to) });
        }
        Track("Title", task.Title, req.Title.Trim());
        Track("Priority", task.Priority.ToString(), req.Priority.ToString());
        Track("Due date", task.DueDate?.ToString("u"), req.DueDate?.ToString("u"));
        Track("Start date", task.StartDate?.ToString("u"), req.StartDate?.ToString("u"));
        Track("Team", task.TeamId?.ToString(), req.TeamId?.ToString());
        if ((task.Description ?? "") != (req.Description ?? "")) { changes.Add("Description"); task.History.Add(new TaskHistory { UserId = me.Id, Action = "Description changed" }); }

        if (task.DueDate != req.DueDate) { task.LastReminderAt = null; task.LastOverdueAlertAt = null; }
        task.Title = req.Title.Trim();
        task.Description = req.Description;
        task.Priority = req.Priority;
        task.StartDate = req.StartDate;
        task.DueDate = req.DueDate;
        task.TeamId = req.TeamId;
        task.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        if (req.AssigneeId != task.AssigneeId && access.CanAssign)
            await AssignAsync(id, new AssignRequest { AssigneeId = req.AssigneeId });
        if (changes.Count > 0)
            await _audit.LogAsync(AuditActions.TaskUpdated, "Task", task.Id, $"Updated {string.Join(", ", changes)}");
        return task;
    }

    public async Task<TaskItem> AssignAsync(int id, AssignRequest req)
    {
        var task = await GetVisibleAsync(id);
        var access = await AccessAsync(task);
        if (!access.CanAssign) throw AppException.Forbidden("You need 'Assign' permission on Tasks.");
        var me = await _current.GetRequiredAsync();
        if (task.AssigneeId == req.AssigneeId) return task;

        User? assignee = req.AssigneeId is null ? null : await ValidateAssigneeAsync(req.AssigneeId.Value);
        var from = task.Assignee?.Name;
        task.AssigneeId = assignee?.Id;
        task.Assignee = assignee;
        if (assignee != null && task.Status == TaskItemStatus.New) task.Status = TaskItemStatus.Assigned;
        if (assignee == null && task.Status == TaskItemStatus.Assigned) task.Status = TaskItemStatus.New;
        if (task.TeamId == null && assignee?.TeamId != null) task.TeamId = assignee.TeamId;
        task.LastReminderAt = null;
        task.UpdatedAt = DateTime.UtcNow;
        task.History.Add(new TaskHistory
        {
            UserId = me.Id, Action = from == null ? "Assigned" : "Reassigned", FromValue = from, ToValue = assignee?.Name ?? "Unassigned"
        });
        if (!string.IsNullOrWhiteSpace(req.Note))
            _db.TaskComments.Add(new TaskComment { TaskId = task.Id, UserId = me.Id, Body = req.Note.Trim() });
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.TaskAssigned, "Task", task.Id,
            $"{(from == null ? "Assigned" : $"Reassigned from {from}")} to {assignee?.UserName ?? "nobody"}");
        if (assignee != null && assignee.Id != me.Id) await NotifyAssignedAsync(task, assignee, me);
        return task;
    }

    public async Task<TaskItem> ChangeStatusAsync(int id, StatusRequest req)
    {
        var task = await GetVisibleAsync(id);
        var access = await AccessAsync(task);
        if (!access.CanChangeStatus) throw AppException.Forbidden();
        if (!access.AllowedStatuses.Contains(req.Status))
            throw AppException.Forbidden($"You cannot set the status to {TaskEmailModel.StatusLabel(req.Status)}.");
        var me = await _current.GetRequiredAsync();

        var oldStatus = task.Status;
        var oldProgress = task.Progress;
        task.Status = req.Status;
        if (req.Progress != null) task.Progress = Math.Clamp(req.Progress.Value, 0, 100);
        if (req.Status == TaskItemStatus.Completed)
        {
            task.Progress = 100;
            task.CompletedAt ??= DateTime.UtcNow;
        }
        else
        {
            task.CompletedAt = null;
            if (oldStatus == TaskItemStatus.Completed && req.Progress == null && task.Progress == 100) task.Progress = 90;
        }
        task.UpdatedAt = DateTime.UtcNow;

        if (oldStatus != task.Status)
            task.History.Add(new TaskHistory { UserId = me.Id, Action = "Status changed", FromValue = TaskEmailModel.StatusLabel(oldStatus), ToValue = TaskEmailModel.StatusLabel(task.Status) });
        if (oldProgress != task.Progress)
            task.History.Add(new TaskHistory { UserId = me.Id, Action = "Progress updated", FromValue = $"{oldProgress}%", ToValue = $"{task.Progress}%" });
        if (!string.IsNullOrWhiteSpace(req.Note))
            _db.TaskComments.Add(new TaskComment { TaskId = task.Id, UserId = me.Id, Body = req.Note.Trim(), IsWorkUpdate = true, ProgressSnapshot = task.Progress });
        await _db.SaveChangesAsync();

        if (oldStatus != task.Status)
        {
            await _audit.LogAsync(AuditActions.TaskStatusChanged, "Task", task.Id, $"{oldStatus} -> {task.Status} ({task.Progress}%)");
            var people = Participants(task).Where(u => u.Id != me.Id).ToList();
            _notifications.Add(people.Select(p => p.Id), $"Task #{task.Id} is now {TaskEmailModel.StatusLabel(task.Status)}",
                $"{me.Name} changed \"{task.Title}\" from {TaskEmailModel.StatusLabel(oldStatus)} to {TaskEmailModel.StatusLabel(task.Status)}.",
                NotificationType.TaskUpdated, task.Id);
            await _db.SaveChangesAsync();
            var baseUrl = await _email.GetBaseUrlAsync();
            foreach (var p in people.Where(p => p.Status == UserStatus.Active))
            {
                var model = TaskEmailModel.Build(task, p, baseUrl, _app);
                model["OldStatus"] = TaskEmailModel.StatusLabel(oldStatus);
                model["ChangedBy"] = me.Name;
                await _email.SendEventAsync(EmailEvents.TaskStatusChanged, new[] { p.Email }, model);
            }
        }
        return task;
    }

    public async Task<TaskComment> AddCommentAsync(int id, string body, bool isWorkUpdate, int? progress,
        IReadOnlyList<StoredFile> files)
    {
        var task = await GetVisibleAsync(id);
        var access = await AccessAsync(task);
        if (!access.CanComment) throw AppException.Forbidden("Archived tasks cannot be commented on.");
        var me = await _current.GetRequiredAsync();
        if (string.IsNullOrWhiteSpace(body) && files.Count == 0) throw new AppException("Comment cannot be empty.");

        if (isWorkUpdate && progress != null && access.CanChangeStatus && progress != task.Progress)
        {
            task.History.Add(new TaskHistory { UserId = me.Id, Action = "Progress updated", FromValue = $"{task.Progress}%", ToValue = $"{progress}%" });
            task.Progress = Math.Clamp(progress.Value, 0, 100);
            if (task.Status is TaskItemStatus.New or TaskItemStatus.Assigned && task.AssigneeId == me.Id && task.Progress > 0)
            {
                task.History.Add(new TaskHistory { UserId = me.Id, Action = "Status changed", FromValue = TaskEmailModel.StatusLabel(task.Status), ToValue = "In Progress" });
                task.Status = TaskItemStatus.InProgress;
            }
        }

        var comment = new TaskComment
        {
            TaskId = task.Id,
            UserId = me.Id,
            Body = (body ?? "").Trim(),
            IsWorkUpdate = isWorkUpdate,
            ProgressSnapshot = isWorkUpdate ? task.Progress : null,
            CreatedAt = DateTime.UtcNow
        };
        foreach (var f in files)
            comment.Attachments.Add(new TaskAttachment
            {
                TaskId = task.Id, FileName = f.OriginalName, StoredName = f.StoredName, ContentType = f.ContentType,
                Size = f.Size, UploadedById = me.Id
            });
        task.UpdatedAt = DateTime.UtcNow;
        _db.TaskComments.Add(comment);
        await _db.SaveChangesAsync();

        var people = Participants(task).Where(u => u.Id != me.Id).ToList();
        _notifications.Add(people.Select(p => p.Id), isWorkUpdate ? $"Work update on #{task.Id}" : $"New comment on #{task.Id}",
            $"{me.Name}: {Cut(comment.Body, 200)}", NotificationType.Comment, task.Id);
        await _db.SaveChangesAsync();
        var baseUrl = await _email.GetBaseUrlAsync();
        foreach (var p in people.Where(p => p.Status == UserStatus.Active))
        {
            var model = TaskEmailModel.Build(task, p, baseUrl, _app);
            model["CommentBy"] = me.Name;
            model["Comment"] = comment.Body + (files.Count > 0 ? $"\n({files.Count} attachment(s))" : "");
            await _email.SendEventAsync(EmailEvents.TaskCommented, new[] { p.Email }, model);
        }
        return comment;
    }

    public async Task SetArchivedAsync(int id, bool archived)
    {
        await _current.EnsureAsync(AppModules.Tasks, PermissionAction.Delete);
        var task = await GetVisibleAsync(id);
        if (task.IsArchived == archived) return;
        task.IsArchived = archived;
        task.ArchivedAt = archived ? DateTime.UtcNow : null;
        task.UpdatedAt = DateTime.UtcNow;
        task.History.Add(new TaskHistory { UserId = _current.RequiredId, Action = archived ? "Archived" : "Restored" });
        await _db.SaveChangesAsync();
        await _audit.LogAsync(archived ? AuditActions.TaskArchived : AuditActions.TaskRestored, "Task", id, task.Title);
    }

    private static IEnumerable<User> Participants(TaskItem t) =>
        new[] { t.Assignee, t.CreatedBy }.Where(u => u != null).Cast<User>().DistinctBy(u => u.Id);

    private async Task NotifyAssignedAsync(TaskItem task, User assignee, User by)
    {
        _notifications.Add(assignee.Id, "New task assigned", $"{by.Name} assigned you #{task.Id} \"{task.Title}\".",
            NotificationType.TaskAssigned, task.Id);
        await _db.SaveChangesAsync();
        var model = TaskEmailModel.Build(task, assignee, await _email.GetBaseUrlAsync(), _app);
        model["AssignedBy"] = by.Name;
        await _email.SendEventAsync(EmailEvents.TaskAssigned, new[] { assignee.Email }, model);
    }

    private static string? Cut(string? s, int max = 500) => s is null ? null : s.Length > max ? s[..max] + "…" : s;
}
