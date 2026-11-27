using System.ComponentModel.DataAnnotations;

namespace TodoReport.Api.Domain;

public class User
{
    public int Id { get; set; }

    /// <summary>Login identifier ("User ID"). Stored lower-cased for uniqueness.</summary>
    [MaxLength(64)] public string UserName { get; set; } = "";
    [MaxLength(150)] public string Name { get; set; } = "";
    [MaxLength(256)] public string Email { get; set; } = "";
    [MaxLength(32)] public string? Mobile { get; set; }

    public int? TeamId { get; set; }
    public Team? Team { get; set; }

    public int RoleId { get; set; }
    public Role Role { get; set; } = null!;

    public string PasswordHash { get; set; } = "";
    /// <summary>Changes whenever credentials/permissions change; invalidates issued tokens.</summary>
    [MaxLength(64)] public string SecurityStamp { get; set; } = Guid.NewGuid().ToString("N");

    public UserStatus Status { get; set; } = UserStatus.Pending;
    public bool IsRootAdmin { get; set; }
    [MaxLength(500)] public string? StatusReason { get; set; }

    public int FailedLoginCount { get; set; }
    public DateTime? LockoutEndUtc { get; set; }
    public DateTime? LastLoginAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
    public int? ApprovedById { get; set; }
    public DateTime? ApprovedAt { get; set; }

    public List<UserPermission> Permissions { get; set; } = new();
}

public class Role
{
    public int Id { get; set; }
    [MaxLength(100)] public string Name { get; set; } = "";
    [MaxLength(500)] public string? Description { get; set; }
    public bool IsSystem { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<RolePermission> Permissions { get; set; } = new();
    public List<User> Users { get; set; } = new();
}

public class RolePermission
{
    public int Id { get; set; }
    public int RoleId { get; set; }
    public Role Role { get; set; } = null!;
    [MaxLength(50)] public string Module { get; set; } = "";
    public PermissionAction Actions { get; set; }
}

/// <summary>Additional per-user grants (assigned by the Root Admin) on top of the role's rights.</summary>
public class UserPermission
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    [MaxLength(50)] public string Module { get; set; } = "";
    public PermissionAction Actions { get; set; }
}

public class Team
{
    public int Id { get; set; }
    [MaxLength(100)] public string Name { get; set; } = "";
    [MaxLength(500)] public string? Description { get; set; }
    public int? LeadId { get; set; }
    public User? Lead { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<User> Members { get; set; } = new();
}

public class TaskItem
{
    public int Id { get; set; }
    [MaxLength(200)] public string Title { get; set; } = "";
    public string? Description { get; set; }
    public TaskPriority Priority { get; set; } = TaskPriority.Medium;
    public TaskItemStatus Status { get; set; } = TaskItemStatus.New;
    public int Progress { get; set; }

    public DateTime? StartDate { get; set; }
    public DateTime? DueDate { get; set; }
    public DateTime? CompletedAt { get; set; }

    public int? AssigneeId { get; set; }
    public User? Assignee { get; set; }
    public int CreatedById { get; set; }
    public User CreatedBy { get; set; } = null!;
    public int? TeamId { get; set; }
    public Team? Team { get; set; }

    public bool IsArchived { get; set; }
    public DateTime? ArchivedAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    public DateTime? LastReminderAt { get; set; }
    public DateTime? LastOverdueAlertAt { get; set; }

    public List<TaskComment> Comments { get; set; } = new();
    public List<TaskAttachment> Attachments { get; set; } = new();
    public List<TaskHistory> History { get; set; } = new();
}

public class TaskComment
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public TaskItem Task { get; set; } = null!;
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public string Body { get; set; } = "";
    /// <summary>True when the comment is an employee work update (progress report).</summary>
    public bool IsWorkUpdate { get; set; }
    public int? ProgressSnapshot { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<TaskAttachment> Attachments { get; set; } = new();
}

public class TaskAttachment
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public TaskItem Task { get; set; } = null!;
    public int? CommentId { get; set; }
    public TaskComment? Comment { get; set; }
    [MaxLength(255)] public string FileName { get; set; } = "";
    [MaxLength(100)] public string StoredName { get; set; } = "";
    [MaxLength(150)] public string ContentType { get; set; } = "application/octet-stream";
    public long Size { get; set; }
    public int UploadedById { get; set; }
    public User UploadedBy { get; set; } = null!;
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
}

public class TaskHistory
{
    public int Id { get; set; }
    public int TaskId { get; set; }
    public TaskItem Task { get; set; } = null!;
    public int? UserId { get; set; }
    public User? User { get; set; }
    [MaxLength(50)] public string Action { get; set; } = "";
    [MaxLength(500)] public string? FromValue { get; set; }
    [MaxLength(500)] public string? ToValue { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Notification
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    [MaxLength(200)] public string Title { get; set; } = "";
    [MaxLength(1000)] public string Message { get; set; } = "";
    public NotificationType Type { get; set; }
    public int? TaskId { get; set; }
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Singleton row (Id = 1) holding SMTP and reminder configuration.</summary>
public class EmailSettings
{
    public int Id { get; set; } = 1;
    public bool Enabled { get; set; }
    [MaxLength(255)] public string? SmtpHost { get; set; }
    public int SmtpPort { get; set; } = 587;
    /// <summary>None, StartTls, SslOnConnect, Auto</summary>
    [MaxLength(20)] public string Security { get; set; } = "StartTls";
    [MaxLength(255)] public string? SmtpUserName { get; set; }
    /// <summary>Protected with ASP.NET Core Data Protection; never returned by the API.</summary>
    public string? SmtpPasswordProtected { get; set; }
    [MaxLength(150)] public string SenderName { get; set; } = "ToDo Report";
    [MaxLength(256)] public string? SenderEmail { get; set; }
    [MaxLength(256)] public string? ReplyToEmail { get; set; }
    /// <summary>Comma-separated admin recipients used for admin notifications (e.g. new registrations).</summary>
    [MaxLength(2000)] public string? AdminRecipients { get; set; }
    /// <summary>Comma-separated CC applied to every outgoing email.</summary>
    [MaxLength(2000)] public string? DefaultCc { get; set; }
    [MaxLength(500)] public string? PublicBaseUrl { get; set; }

    public bool RemindersEnabled { get; set; } = true;
    public int ReminderDaysBefore { get; set; } = 1;
    public int ReminderRepeatHours { get; set; } = 24;
    public bool OverdueAlertsEnabled { get; set; } = true;
    public int OverdueRepeatHours { get; set; } = 24;
    public DateTime? UpdatedAt { get; set; }
}

public class EmailTemplate
{
    public int Id { get; set; }
    [MaxLength(50)] public string EventKey { get; set; } = "";
    [MaxLength(150)] public string Name { get; set; } = "";
    public bool IsEnabled { get; set; } = true;
    [MaxLength(300)] public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    /// <summary>Comma-separated additional recipients (To).</summary>
    [MaxLength(2000)] public string? ExtraRecipients { get; set; }
    [MaxLength(2000)] public string? Cc { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public class EmailLog
{
    public int Id { get; set; }
    [MaxLength(50)] public string EventKey { get; set; } = "";
    [MaxLength(2000)] public string To { get; set; } = "";
    [MaxLength(2000)] public string? Cc { get; set; }
    [MaxLength(300)] public string Subject { get; set; } = "";
    public EmailLogStatus Status { get; set; }
    [MaxLength(2000)] public string? Error { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? SentAt { get; set; }
}

/// <summary>Singleton row (Id = 1) with branding.</summary>
public class SiteSettings
{
    public int Id { get; set; } = 1;
    [MaxLength(100)] public string AppName { get; set; } = "ToDo Report";
    [MaxLength(300)] public string FooterText { get; set; } = "";
    [MaxLength(100)] public string? LogoFile { get; set; }
    [MaxLength(100)] public string? LogoContentType { get; set; }
    [MaxLength(100)] public string? FaviconFile { get; set; }
    [MaxLength(100)] public string? FaviconContentType { get; set; }
    public bool AllowSelfRegistration { get; set; } = true;
    public DateTime? UpdatedAt { get; set; }
}

public class AuditLog
{
    public long Id { get; set; }
    public int? UserId { get; set; }
    [MaxLength(150)] public string? UserName { get; set; }
    [MaxLength(80)] public string Action { get; set; } = "";
    [MaxLength(50)] public string EntityType { get; set; } = "";
    [MaxLength(50)] public string? EntityId { get; set; }
    [MaxLength(4000)] public string? Details { get; set; }
    [MaxLength(64)] public string? IpAddress { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class PasswordResetToken
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    [MaxLength(128)] public string TokenHash { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
