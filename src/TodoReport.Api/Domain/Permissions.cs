namespace TodoReport.Api.Domain;

/// <summary>Module-wise rights. Stored as a bit mask per module.</summary>
[Flags]
public enum PermissionAction
{
    None = 0,
    View = 1,
    Add = 2,
    Edit = 4,
    Delete = 8,
    Approve = 16,
    Export = 32,
    Assign = 64,
    All = View | Add | Edit | Delete | Approve | Export | Assign
}

public static class AppModules
{
    public const string Users = "Users";
    public const string Teams = "Teams";
    public const string Roles = "Roles";
    public const string Tasks = "Tasks";
    public const string Reports = "Reports";
    public const string EmailSettings = "EmailSettings";
    public const string SiteSettings = "SiteSettings";
    public const string AuditLogs = "AuditLogs";

    public static readonly IReadOnlyList<ModuleDefinition> All = new[]
    {
        new ModuleDefinition(Users, "User Management", PermissionAction.All),
        new ModuleDefinition(Teams, "Team Management", PermissionAction.View | PermissionAction.Add | PermissionAction.Edit | PermissionAction.Delete | PermissionAction.Export | PermissionAction.Assign),
        new ModuleDefinition(Roles, "Roles & Permissions", PermissionAction.View | PermissionAction.Add | PermissionAction.Edit | PermissionAction.Delete | PermissionAction.Assign),
        new ModuleDefinition(Tasks, "Task Management", PermissionAction.All),
        new ModuleDefinition(Reports, "Performance Dashboard", PermissionAction.View | PermissionAction.Export),
        new ModuleDefinition(EmailSettings, "Email Settings", PermissionAction.View | PermissionAction.Edit),
        new ModuleDefinition(SiteSettings, "Site Settings", PermissionAction.View | PermissionAction.Edit),
        new ModuleDefinition(AuditLogs, "Audit Logs", PermissionAction.View | PermissionAction.Export),
    };

    public static bool IsValid(string module) => All.Any(m => m.Key == module);

    public static PermissionAction Supported(string module) =>
        All.FirstOrDefault(m => m.Key == module)?.SupportedActions ?? PermissionAction.None;
}

public record ModuleDefinition(string Key, string Name, PermissionAction SupportedActions);

public static class SystemRoles
{
    public const string Admin = "Admin";
    public const string TeamLead = "Team Lead";
    public const string Employee = "Employee";
}
