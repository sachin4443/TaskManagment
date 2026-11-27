using System.ComponentModel.DataAnnotations;
using TodoReport.Api.Domain;

namespace TodoReport.Api.Contracts;

public class TaskQuery
{
    public string? Search { get; set; }
    /// <summary>Comma-separated statuses.</summary>
    public string? Status { get; set; }
    public TaskPriority? Priority { get; set; }
    public int? AssigneeId { get; set; }
    public int? TeamId { get; set; }
    public int? CreatedById { get; set; }
    /// <summary>all | assigned (to me) | created (by me)</summary>
    public string? Scope { get; set; }
    public bool? Overdue { get; set; }
    public bool Archived { get; set; }
    public DateTime? DueFrom { get; set; }
    public DateTime? DueTo { get; set; }
    /// <summary>due | -due | created | -created | priority | -priority | status | title | progress</summary>
    public string? Sort { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public record TaskListItem(int Id, string Title, TaskPriority Priority, TaskItemStatus Status, int Progress,
    DateTime? DueDate, int? AssigneeId, string? AssigneeName, int? TeamId, string? TeamName, int CreatedById,
    string CreatedByName, DateTime CreatedAt, DateTime? UpdatedAt, bool IsOverdue, bool IsArchived,
    int CommentCount, int AttachmentCount);

public record AttachmentDto(int Id, string FileName, string ContentType, long Size, int UploadedById,
    string UploadedByName, DateTime UploadedAt, int? CommentId, bool CanDelete);

public record CommentDto(int Id, int UserId, string UserName, string Body, bool IsWorkUpdate, int? ProgressSnapshot,
    DateTime CreatedAt, IReadOnlyList<AttachmentDto> Attachments);

public record HistoryDto(int Id, string Action, string? FromValue, string? ToValue, string? UserName, DateTime CreatedAt);

public record TaskAccessDto(bool CanEdit, bool CanAssign, bool CanChangeStatus, bool CanArchive, bool CanDelete,
    bool CanComment, IReadOnlyList<TaskItemStatus> AllowedStatuses);

public record TaskDetailDto(int Id, string Title, string? Description, TaskPriority Priority, TaskItemStatus Status,
    int Progress, DateTime? StartDate, DateTime? DueDate, DateTime? CompletedAt, int? AssigneeId, string? AssigneeName,
    int? TeamId, string? TeamName, int CreatedById, string CreatedByName, DateTime CreatedAt, DateTime? UpdatedAt,
    bool IsArchived, bool IsOverdue, IReadOnlyList<CommentDto> Comments, IReadOnlyList<AttachmentDto> Attachments,
    IReadOnlyList<HistoryDto> History, TaskAccessDto Access);

public class TaskRequest
{
    [Required, StringLength(200, MinimumLength = 2)] public string Title { get; set; } = "";
    [StringLength(20000)] public string? Description { get; set; }
    public TaskPriority Priority { get; set; } = TaskPriority.Medium;
    public DateTime? StartDate { get; set; }
    public DateTime? DueDate { get; set; }
    public int? AssigneeId { get; set; }
    public int? TeamId { get; set; }
}

public class AssignRequest
{
    public int? AssigneeId { get; set; }
    [StringLength(2000)] public string? Note { get; set; }
}

public class StatusRequest
{
    [Required] public TaskItemStatus Status { get; set; }
    [Range(0, 100)] public int? Progress { get; set; }
    [StringLength(4000)] public string? Note { get; set; }
}

public class BulkTaskRequest
{
    [Required] public List<int> TaskIds { get; set; } = new();
}
