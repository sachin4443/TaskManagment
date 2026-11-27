using System.ComponentModel.DataAnnotations;

namespace TodoReport.Api.Contracts;

public record SiteSettingsDto(string AppName, string FooterText, bool HasLogo, bool HasFavicon, bool AllowSelfRegistration,
    DateTime? UpdatedAt);

public class SiteSettingsRequest
{
    [Required, StringLength(100, MinimumLength = 1)] public string AppName { get; set; } = "";
    [StringLength(300)] public string? FooterText { get; set; }
    public bool AllowSelfRegistration { get; set; } = true;
}

public record EmailSettingsDto(bool Enabled, string? SmtpHost, int SmtpPort, string Security, string? SmtpUserName,
    bool HasPassword, string SenderName, string? SenderEmail, string? ReplyToEmail, string? AdminRecipients,
    string? DefaultCc, string? PublicBaseUrl, bool RemindersEnabled, int ReminderDaysBefore, int ReminderRepeatHours,
    bool OverdueAlertsEnabled, int OverdueRepeatHours);

public class EmailSettingsRequest
{
    public bool Enabled { get; set; }
    [StringLength(255)] public string? SmtpHost { get; set; }
    [Range(1, 65535)] public int SmtpPort { get; set; } = 587;
    [RegularExpression("^(None|StartTls|SslOnConnect|Auto)$")] public string Security { get; set; } = "StartTls";
    [StringLength(255)] public string? SmtpUserName { get; set; }
    /// <summary>Leave null to keep the stored password; empty string clears it.</summary>
    [StringLength(500)] public string? SmtpPassword { get; set; }
    [Required, StringLength(150)] public string SenderName { get; set; } = "";
    [EmailAddress, StringLength(256)] public string? SenderEmail { get; set; }
    [EmailAddress, StringLength(256)] public string? ReplyToEmail { get; set; }
    [StringLength(2000)] public string? AdminRecipients { get; set; }
    [StringLength(2000)] public string? DefaultCc { get; set; }
    [StringLength(500), Url] public string? PublicBaseUrl { get; set; }
    public bool RemindersEnabled { get; set; } = true;
    [Range(0, 30)] public int ReminderDaysBefore { get; set; } = 1;
    [Range(1, 720)] public int ReminderRepeatHours { get; set; } = 24;
    public bool OverdueAlertsEnabled { get; set; } = true;
    [Range(1, 720)] public int OverdueRepeatHours { get; set; } = 24;
}

public record EmailTemplateDto(int Id, string EventKey, string Name, string Description, bool IsEnabled, string Subject,
    string Body, string? ExtraRecipients, string? Cc, string[] Placeholders, DateTime? UpdatedAt);

public class EmailTemplateRequest
{
    public bool IsEnabled { get; set; }
    [Required, StringLength(300)] public string Subject { get; set; } = "";
    [Required, StringLength(50000)] public string Body { get; set; } = "";
    [StringLength(2000)] public string? ExtraRecipients { get; set; }
    [StringLength(2000)] public string? Cc { get; set; }
}

public class TestEmailRequest
{
    [Required, EmailAddress] public string To { get; set; } = "";
}

public record EmailLogDto(int Id, string EventKey, string To, string? Cc, string Subject, string Status, string? Error,
    DateTime CreatedAt, DateTime? SentAt);

public record AuditLogDto(long Id, int? UserId, string? UserName, string Action, string EntityType, string? EntityId,
    string? Details, string? IpAddress, DateTime CreatedAt);

public record NotificationDto(int Id, string Title, string Message, string Type, int? TaskId, bool IsRead, DateTime CreatedAt);
