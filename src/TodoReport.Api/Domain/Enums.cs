namespace TodoReport.Api.Domain;

public enum UserStatus
{
    Pending = 0,
    Active = 1,
    Rejected = 2,
    Inactive = 3
}

/// <summary>Lifecycle states of a task.</summary>
public enum TaskItemStatus
{
    New = 0,
    Assigned = 1,
    InProgress = 2,
    OnHold = 3,
    InReview = 4,
    Completed = 5,
    Cancelled = 6
}

public enum TaskPriority
{
    Low = 0,
    Medium = 1,
    High = 2,
    Critical = 3
}

public enum NotificationType
{
    Info = 0,
    TaskAssigned = 1,
    TaskUpdated = 2,
    Comment = 3,
    DeadlineUpcoming = 4,
    Overdue = 5,
    Account = 6
}

public enum EmailLogStatus
{
    Queued = 0,
    Sent = 1,
    Failed = 2,
    Skipped = 3
}

public static class TaskStatusRules
{
    public static bool IsClosed(TaskItemStatus s) => s is TaskItemStatus.Completed or TaskItemStatus.Cancelled;
}
