using System.ComponentModel.DataAnnotations;
using TodoReport.Api.Domain;

namespace TodoReport.Api.Contracts;

public record UserDto(int Id, string UserName, string Name, string Email, string? Mobile, int? TeamId, string? TeamName,
    int RoleId, string RoleName, UserStatus Status, bool IsRootAdmin, string? StatusReason, DateTime CreatedAt,
    DateTime? LastLoginAt, bool HasCustomPermissions);

public class UserQuery
{
    public string? Search { get; set; }
    public UserStatus? Status { get; set; }
    public int? TeamId { get; set; }
    public int? RoleId { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public class CreateUserRequest
{
    [Required, StringLength(64, MinimumLength = 3)] public string UserName { get; set; } = "";
    [Required, StringLength(150, MinimumLength = 2)] public string Name { get; set; } = "";
    [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = "";
    [StringLength(32)] public string? Mobile { get; set; }
    public int? TeamId { get; set; }
    [Required] public int RoleId { get; set; }
    /// <summary>Optional initial password. When empty, the user gets an email link to set one.</summary>
    [StringLength(128)] public string? Password { get; set; }
    public bool SendWelcomeEmail { get; set; } = true;
}

public class UpdateUserRequest
{
    [Required, StringLength(150, MinimumLength = 2)] public string Name { get; set; } = "";
    [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = "";
    [StringLength(32)] public string? Mobile { get; set; }
    public int? TeamId { get; set; }
    [Required] public int RoleId { get; set; }
}

public class StatusChangeRequest
{
    [StringLength(500)] public string? Reason { get; set; }
}

public class AdminSetPasswordRequest
{
    [Required, StringLength(128, MinimumLength = 8)] public string Password { get; set; } = "";
}

public class UserPermissionsRequest
{
    public Dictionary<string, string[]> Permissions { get; set; } = new();
}

public record UserPermissionsDto(Dictionary<string, string[]> RolePermissions, Dictionary<string, string[]> CustomPermissions);

public record ImportResultDto(int Created, int Skipped, IReadOnlyList<string> CreatedUserNames);
