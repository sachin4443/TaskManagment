using TodoReport.Api.Data;
using TodoReport.Api.Domain;
using TodoReport.Api.Infrastructure;

namespace TodoReport.Api.Services;

public static class AuditActions
{
    public const string Setup = "Setup.RootAdminCreated";
    public const string Login = "Auth.Login";
    public const string LoginFailed = "Auth.LoginFailed";
    public const string Logout = "Auth.Logout";
    public const string Register = "Auth.Register";
    public const string PasswordResetRequested = "Auth.PasswordResetRequested";
    public const string PasswordReset = "Auth.PasswordReset";
    public const string PasswordChanged = "Auth.PasswordChanged";
    public const string UserCreated = "User.Created";
    public const string UserUpdated = "User.Updated";
    public const string UserApproved = "User.Approved";
    public const string UserRejected = "User.Rejected";
    public const string UserDeactivated = "User.Deactivated";
    public const string UserActivated = "User.Activated";
    public const string UserImported = "User.Imported";
    public const string UserPermissionsChanged = "User.PermissionsChanged";
    public const string UserDeleted = "User.Deleted";
    public const string TeamCreated = "Team.Created";
    public const string TeamUpdated = "Team.Updated";
    public const string TeamDeleted = "Team.Deleted";
    public const string TeamMembersChanged = "Team.MembersChanged";
    public const string RoleCreated = "Role.Created";
    public const string RoleUpdated = "Role.Updated";
    public const string RoleDeleted = "Role.Deleted";
    public const string TaskCreated = "Task.Created";
    public const string TaskUpdated = "Task.Updated";
    public const string TaskAssigned = "Task.Assigned";
    public const string TaskStatusChanged = "Task.StatusChanged";
    public const string TaskArchived = "Task.Archived";
    public const string TaskRestored = "Task.Restored";
    public const string TaskDeleted = "Task.Deleted";
    public const string AttachmentUploaded = "Task.AttachmentUploaded";
    public const string AttachmentDeleted = "Task.AttachmentDeleted";
    public const string EmailSettingsUpdated = "Settings.EmailUpdated";
    public const string EmailTemplateUpdated = "Settings.EmailTemplateUpdated";
    public const string SiteSettingsUpdated = "Settings.SiteUpdated";
}

public class AuditService
{
    private readonly AppDbContext _db;
    private readonly CurrentUser _current;

    public AuditService(AppDbContext db, CurrentUser current)
    {
        _db = db;
        _current = current;
    }

    /// <summary>Adds an audit entry and saves it immediately.</summary>
    public async Task LogAsync(string action, string entityType, object? entityId = null, string? details = null,
        User? actorOverride = null)
    {
        var actor = actorOverride ?? await _current.GetAsync();
        _db.AuditLogs.Add(new AuditLog
        {
            Action = action,
            EntityType = entityType,
            EntityId = entityId?.ToString(),
            Details = details is { Length: > 4000 } ? details[..4000] : details,
            UserId = actor?.Id,
            UserName = actor is null ? null : $"{actor.Name} ({actor.UserName})",
            IpAddress = _current.IpAddress,
            CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
    }
}
