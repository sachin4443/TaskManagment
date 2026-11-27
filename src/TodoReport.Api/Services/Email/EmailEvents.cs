namespace TodoReport.Api.Services.Email;

public record EmailEventDefinition(string Key, string Name, string Description, string[] Placeholders,
    string DefaultSubject, string DefaultBody);

/// <summary>Catalog of email events. Each event has an editable template that can be enabled or disabled individually.</summary>
public static class EmailEvents
{
    public const string UserRegistered = "UserRegistered";
    public const string RegistrationAdminAlert = "RegistrationAdminAlert";
    public const string AccountApproved = "AccountApproved";
    public const string AccountRejected = "AccountRejected";
    public const string AccountCreated = "AccountCreated";
    public const string PasswordReset = "PasswordReset";
    public const string TaskAssigned = "TaskAssigned";
    public const string TaskStatusChanged = "TaskStatusChanged";
    public const string TaskCommented = "TaskCommented";
    public const string DeadlineReminder = "DeadlineReminder";
    public const string OverdueAlert = "OverdueAlert";

    private static readonly string[] Common = { "AppName", "AppUrl", "Name", "UserName", "Email" };
    private static readonly string[] TaskCommon = Common.Concat(new[] { "TaskId", "TaskTitle", "TaskUrl", "Priority", "Status", "DueDate", "Progress" }).ToArray();

    private static string Wrap(string inner) =>
        "<div style=\"font-family:Segoe UI,Arial,sans-serif;font-size:14px;color:#1f2937\">" +
        "<h2 style=\"color:#2563eb;margin:0 0 16px\">{{AppName}}</h2>" + inner +
        "<p style=\"color:#6b7280;font-size:12px;margin-top:24px\">This is an automated message from {{AppName}}.</p></div>";

    public static readonly IReadOnlyList<EmailEventDefinition> All = new[]
    {
        new EmailEventDefinition(UserRegistered, "Registration received",
            "Sent to a user after self-registration while the account awaits approval.", Common,
            "{{AppName}}: registration received",
            Wrap("<p>Hello {{Name}},</p><p>Thank you for registering with User ID <b>{{UserName}}</b>. Your account is pending administrator approval. You will receive an email once it has been reviewed.</p>")),
        new EmailEventDefinition(RegistrationAdminAlert, "New registration (admin alert)",
            "Sent to the admin recipients when a new user registers and needs approval.", Common.Concat(new[] { "Mobile", "Team", "ReviewUrl" }).ToArray(),
            "{{AppName}}: new registration awaiting approval - {{Name}}",
            Wrap("<p>A new user has registered and is awaiting approval.</p><ul><li>Name: {{Name}}</li><li>User ID: {{UserName}}</li><li>Email: {{Email}}</li><li>Mobile: {{Mobile}}</li><li>Team: {{Team}}</li></ul><p><a href=\"{{ReviewUrl}}\">Review pending users</a></p>")),
        new EmailEventDefinition(AccountApproved, "Account approved",
            "Sent when an administrator approves a registration.", Common.Concat(new[] { "LoginUrl" }).ToArray(),
            "{{AppName}}: your account has been approved",
            Wrap("<p>Hello {{Name}},</p><p>Your account has been approved. You can now <a href=\"{{LoginUrl}}\">sign in</a> with User ID <b>{{UserName}}</b>.</p>")),
        new EmailEventDefinition(AccountRejected, "Account rejected",
            "Sent when an administrator rejects a registration.", Common.Concat(new[] { "Reason" }).ToArray(),
            "{{AppName}}: registration update",
            Wrap("<p>Hello {{Name}},</p><p>We are sorry, your registration was not approved.</p><p>Reason: {{Reason}}</p>")),
        new EmailEventDefinition(AccountCreated, "Account created by admin",
            "Sent when an administrator creates or imports a user. Contains a link to set the password.", Common.Concat(new[] { "SetPasswordUrl" }).ToArray(),
            "{{AppName}}: your account is ready",
            Wrap("<p>Hello {{Name}},</p><p>An account has been created for you with User ID <b>{{UserName}}</b>.</p><p><a href=\"{{SetPasswordUrl}}\">Set your password</a> (link valid for 72 hours).</p>")),
        new EmailEventDefinition(PasswordReset, "Password reset",
            "Sent when a user requests a password reset.", Common.Concat(new[] { "ResetUrl", "ExpiresInMinutes" }).ToArray(),
            "{{AppName}}: reset your password",
            Wrap("<p>Hello {{Name}},</p><p>We received a request to reset your password. <a href=\"{{ResetUrl}}\">Click here to choose a new password</a>. The link expires in {{ExpiresInMinutes}} minutes.</p><p>If you did not request this, you can ignore this email.</p>")),
        new EmailEventDefinition(TaskAssigned, "Task assigned",
            "Sent to the assignee when a task is assigned or reassigned.", TaskCommon.Concat(new[] { "AssignedBy" }).ToArray(),
            "{{AppName}}: task #{{TaskId}} assigned to you - {{TaskTitle}}",
            Wrap("<p>Hello {{Name}},</p><p>{{AssignedBy}} assigned you a task.</p><table cellpadding=\"4\"><tr><td><b>Task</b></td><td>#{{TaskId}} {{TaskTitle}}</td></tr><tr><td><b>Priority</b></td><td>{{Priority}}</td></tr><tr><td><b>Due</b></td><td>{{DueDate}}</td></tr></table><p><a href=\"{{TaskUrl}}\">Open task</a></p>")),
        new EmailEventDefinition(TaskStatusChanged, "Task status updated",
            "Sent to the task creator and assignee when the status changes.", TaskCommon.Concat(new[] { "OldStatus", "ChangedBy" }).ToArray(),
            "{{AppName}}: task #{{TaskId}} is now {{Status}}",
            Wrap("<p>Hello {{Name}},</p><p>{{ChangedBy}} changed the status of <b>#{{TaskId}} {{TaskTitle}}</b> from {{OldStatus}} to <b>{{Status}}</b> (progress {{Progress}}%).</p><p><a href=\"{{TaskUrl}}\">Open task</a></p>")),
        new EmailEventDefinition(TaskCommented, "Task comment / work update",
            "Sent to task participants when someone comments or submits a work update.", TaskCommon.Concat(new[] { "CommentBy", "Comment" }).ToArray(),
            "{{AppName}}: new update on task #{{TaskId}}",
            Wrap("<p>Hello {{Name}},</p><p>{{CommentBy}} posted on <b>#{{TaskId}} {{TaskTitle}}</b>:</p><blockquote style=\"border-left:3px solid #d1d5db;padding-left:8px\">{{Comment}}</blockquote><p><a href=\"{{TaskUrl}}\">Open task</a></p>")),
        new EmailEventDefinition(DeadlineReminder, "Upcoming deadline reminder",
            "Sent to the assignee before the due date (configurable lead time and repeat interval).", TaskCommon,
            "{{AppName}}: reminder - task #{{TaskId}} is due {{DueDate}}",
            Wrap("<p>Hello {{Name}},</p><p>This is a reminder that <b>#{{TaskId}} {{TaskTitle}}</b> is due on <b>{{DueDate}}</b>. Current status: {{Status}} ({{Progress}}%).</p><p><a href=\"{{TaskUrl}}\">Open task</a></p>")),
        new EmailEventDefinition(OverdueAlert, "Overdue alert",
            "Sent to the assignee and creator when a task passes its due date without being completed.", TaskCommon,
            "{{AppName}}: OVERDUE - task #{{TaskId}} {{TaskTitle}}",
            Wrap("<p>Hello {{Name}},</p><p style=\"color:#dc2626\"><b>#{{TaskId}} {{TaskTitle}}</b> was due on {{DueDate}} and is overdue.</p><p>Current status: {{Status}} ({{Progress}}%).</p><p><a href=\"{{TaskUrl}}\">Open task</a></p>")),
    };

    public static EmailEventDefinition? Find(string key) => All.FirstOrDefault(e => e.Key == key);
}
