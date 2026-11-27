using System.ComponentModel.DataAnnotations;

namespace TodoReport.Api.Contracts;

public record SetupStatusDto(bool NeedsSetup, string AppName);

public class SetupRequest
{
    [Required, StringLength(64, MinimumLength = 3)] public string UserName { get; set; } = "";
    [Required, StringLength(150, MinimumLength = 2)] public string Name { get; set; } = "";
    [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = "";
    [Required, StringLength(128, MinimumLength = 8)] public string Password { get; set; } = "";
}

public class LoginRequest
{
    /// <summary>User ID or email.</summary>
    [Required, StringLength(256)] public string Login { get; set; } = "";
    [Required, StringLength(128)] public string Password { get; set; } = "";
}

public class RegisterRequest
{
    [Required, StringLength(64, MinimumLength = 3)] public string UserName { get; set; } = "";
    [Required, StringLength(150, MinimumLength = 2)] public string Name { get; set; } = "";
    [Required, EmailAddress, StringLength(256)] public string Email { get; set; } = "";
    [StringLength(32)] public string? Mobile { get; set; }
    public int? TeamId { get; set; }
    [Required, StringLength(128, MinimumLength = 8)] public string Password { get; set; } = "";
}

public class ForgotPasswordRequest
{
    [Required, StringLength(256)] public string Login { get; set; } = "";
}

public class ResetPasswordRequest
{
    [Required] public string Token { get; set; } = "";
    [Required, StringLength(128, MinimumLength = 8)] public string Password { get; set; } = "";
}

public class ChangePasswordRequest
{
    [Required] public string CurrentPassword { get; set; } = "";
    [Required, StringLength(128, MinimumLength = 8)] public string NewPassword { get; set; } = "";
}

public class UpdateProfileRequest
{
    [Required, StringLength(150, MinimumLength = 2)] public string Name { get; set; } = "";
    [StringLength(32)] public string? Mobile { get; set; }
}

public record MeDto(int Id, string UserName, string Name, string Email, string? Mobile, int? TeamId, string? TeamName,
    int RoleId, string RoleName, bool IsRootAdmin, bool IsTeamLead, IReadOnlyList<int> LedTeamIds,
    Dictionary<string, string[]> Permissions);

public record LoginResponse(string Token, DateTime ExpiresAt, MeDto User);
