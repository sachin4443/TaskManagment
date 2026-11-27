using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Contracts;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;
using TodoReport.Api.Infrastructure;
using TodoReport.Api.Services;
using TodoReport.Api.Services.Email;

namespace TodoReport.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private readonly AppDbContext _db;
    private readonly PasswordService _passwords;
    private readonly TokenService _tokens;
    private readonly AuditService _audit;
    private readonly EmailService _email;
    private readonly PasswordResetService _resets;
    private readonly CurrentUser _current;
    private readonly NotificationService _notifications;

    public AuthController(AppDbContext db, PasswordService passwords, TokenService tokens, AuditService audit,
        EmailService email, PasswordResetService resets, CurrentUser current, NotificationService notifications)
    {
        _db = db;
        _passwords = passwords;
        _tokens = tokens;
        _audit = audit;
        _email = email;
        _resets = resets;
        _current = current;
        _notifications = notifications;
    }

    [HttpPost("login")]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest req)
    {
        var login = req.Login.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.UserName == login || u.Email == login);
        const string invalid = "Invalid User ID/email or password.";

        if (user is null)
        {
            // Spend comparable time hashing to reduce user enumeration through timing.
            _passwords.VerifyDummy(req.Password);
            throw new AppException(invalid, StatusCodes.Status401Unauthorized);
        }

        if (user.LockoutEndUtc > DateTime.UtcNow)
            throw new AppException("Too many failed attempts. Try again later or reset your password.", StatusCodes.Status423Locked, "locked");

        if (!_passwords.Verify(user, req.Password, out var rehash))
        {
            user.FailedLoginCount++;
            if (user.FailedLoginCount >= MaxFailedAttempts)
            {
                user.LockoutEndUtc = DateTime.UtcNow.Add(LockoutDuration);
                user.FailedLoginCount = 0;
            }
            await _db.SaveChangesAsync();
            await _audit.LogAsync(AuditActions.LoginFailed, "User", user.Id, "Invalid password", user);
            throw new AppException(invalid, StatusCodes.Status401Unauthorized);
        }

        // Status checks happen only after the password is verified so account state is not leaked.
        switch (user.Status)
        {
            case UserStatus.Pending:
                throw new AppException("Your account is awaiting administrator approval.", StatusCodes.Status403Forbidden, "pending");
            case UserStatus.Rejected:
                throw new AppException("Your registration was rejected. Please contact an administrator.", StatusCodes.Status403Forbidden, "rejected");
            case UserStatus.Inactive:
                throw new AppException("Your account has been deactivated. Please contact an administrator.", StatusCodes.Status403Forbidden, "inactive");
        }

        if (rehash) user.PasswordHash = _passwords.Hash(user, req.Password);
        user.FailedLoginCount = 0;
        user.LockoutEndUtc = null;
        user.LastLoginAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.Login, "User", user.Id, null, user);

        var (token, exp) = _tokens.Create(user);
        return new LoginResponse(token, exp, await Mapping.BuildMeAsync(_db, user));
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await _audit.LogAsync(AuditActions.Logout, "User", _current.Id);
        return NoContent();
    }

    /// <summary>Signs out every session of the current user by rotating the security stamp.</summary>
    [Authorize]
    [HttpPost("logout-all")]
    public async Task<IActionResult> LogoutAll()
    {
        var user = await _db.Users.FirstAsync(u => u.Id == _current.RequiredId);
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.Logout, "User", user.Id, "Signed out all sessions", user);
        return NoContent();
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<MeDto> Me() => await Mapping.BuildMeAsync(_db, await _current.GetRequiredAsync());

    [Authorize]
    [HttpPut("me")]
    public async Task<MeDto> UpdateProfile(UpdateProfileRequest req)
    {
        var mobile = Mapping.NormalizeMobile(req.Mobile);
        if (mobile != null && !UserImportService.MobileRegex().IsMatch(mobile)) throw new AppException("Mobile number is not valid.");
        var user = await _db.Users.FirstAsync(u => u.Id == _current.RequiredId);
        user.Name = req.Name.Trim();
        user.Mobile = mobile;
        user.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return await Mapping.BuildMeAsync(_db, user);
    }

    [Authorize]
    [HttpPost("change-password")]
    public async Task<ActionResult<LoginResponse>> ChangePassword(ChangePasswordRequest req)
    {
        var user = await _db.Users.FirstAsync(u => u.Id == _current.RequiredId);
        if (!_passwords.Verify(user, req.CurrentPassword, out _)) throw new AppException("Current password is incorrect.");
        PasswordService.EnsureValid(req.NewPassword);
        user.PasswordHash = _passwords.Hash(user, req.NewPassword);
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.PasswordChanged, "User", user.Id, null, user);
        var (token, exp) = _tokens.Create(user);
        return new LoginResponse(token, exp, await Mapping.BuildMeAsync(_db, user));
    }

    [HttpPost("register")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Register(RegisterRequest req)
    {
        var site = await _db.SiteSettings.AsNoTracking().FirstOrDefaultAsync();
        if (site is { AllowSelfRegistration: false }) throw AppException.Forbidden("Self-registration is disabled.");
        if (!await _db.Users.AnyAsync(u => u.IsRootAdmin)) throw new AppException("The application has not been set up yet.");

        var userName = Mapping.NormalizeUserName(req.UserName);
        var email = Mapping.NormalizeEmail(req.Email);
        var mobile = Mapping.NormalizeMobile(req.Mobile);
        if (!UserImportService.UserNameRegex().IsMatch(userName)) throw new AppException("User ID must be 3-64 characters (letters, digits, . _ -).");
        if (!EmailService.IsValidEmail(email)) throw new AppException("Email is not valid.");
        if (mobile != null && !UserImportService.MobileRegex().IsMatch(mobile)) throw new AppException("Mobile number is not valid.");
        PasswordService.EnsureValid(req.Password);
        if (await _db.Users.AnyAsync(u => u.UserName == userName)) throw AppException.Conflict("This User ID is already taken.");
        if (await _db.Users.AnyAsync(u => u.Email == email)) throw AppException.Conflict("An account with this email already exists.");
        Team? team = null;
        if (req.TeamId != null)
            team = await _db.Teams.FirstOrDefaultAsync(t => t.Id == req.TeamId && t.IsActive) ?? throw new AppException("Selected team does not exist.");

        var role = await _db.Roles.FirstAsync(r => r.Name == SystemRoles.Employee);
        var user = new User
        {
            UserName = userName, Name = req.Name.Trim(), Email = email, Mobile = mobile, TeamId = team?.Id,
            RoleId = role.Id, Status = UserStatus.Pending
        };
        user.PasswordHash = _passwords.Hash(user, req.Password);
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.Register, "User", user.Id, $"Self-registration by {user.UserName}", user);

        // In-app alert to everyone who can approve users.
        var approvers = await ApproverIdsAsync();
        _notifications.Add(approvers, "New registration", $"{user.Name} ({user.UserName}) registered and awaits approval.", NotificationType.Account);
        await _db.SaveChangesAsync();

        var model = new Dictionary<string, string?>
        {
            ["Name"] = user.Name, ["UserName"] = user.UserName, ["Email"] = user.Email, ["Mobile"] = user.Mobile ?? "-",
            ["Team"] = team?.Name ?? "-", ["ReviewUrl"] = $"{await _email.GetBaseUrlAsync()}/users?status=Pending"
        };
        await _email.SendEventAsync(EmailEvents.UserRegistered, new[] { user.Email }, model);
        await _email.SendEventAsync(EmailEvents.RegistrationAdminAlert, Array.Empty<string>(), model, includeAdminRecipients: true);

        return Ok(new { message = "Registration submitted. You can sign in once an administrator approves your account." });
    }

    [HttpPost("forgot-password")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest req)
    {
        var login = req.Login.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.UserName == login || u.Email == login);
        if (user is { Status: UserStatus.Active })
        {
            const int minutes = 60;
            var token = await _resets.CreateTokenAsync(user, TimeSpan.FromMinutes(minutes));
            var url = $"{await _email.GetBaseUrlAsync()}/reset-password?token={Uri.EscapeDataString(token)}";
            await _email.SendEventAsync(EmailEvents.PasswordReset, new[] { user.Email }, new Dictionary<string, string?>
            {
                ["Name"] = user.Name, ["UserName"] = user.UserName, ["Email"] = user.Email, ["ResetUrl"] = url,
                ["ExpiresInMinutes"] = minutes.ToString()
            });
            await _audit.LogAsync(AuditActions.PasswordResetRequested, "User", user.Id, null, user);
        }
        // Always the same answer to avoid account enumeration.
        return Ok(new { message = "If an active account matches, a password reset link has been sent to its email address." });
    }

    [HttpPost("reset-password")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest req)
    {
        var user = await _resets.ResetAsync(req.Token, req.Password);
        await _audit.LogAsync(AuditActions.PasswordReset, "User", user.Id, null, user);
        return Ok(new { message = "Your password has been updated. You can now sign in." });
    }

    private async Task<List<int>> ApproverIdsAsync()
    {
        const int approve = (int)PermissionAction.Approve;
        var roleIds = (await _db.RolePermissions.AsNoTracking().Where(p => p.Module == AppModules.Users).ToListAsync())
            .Where(p => ((int)p.Actions & approve) == approve).Select(p => p.RoleId).ToList();
        var customIds = (await _db.UserPermissions.AsNoTracking().Where(p => p.Module == AppModules.Users).ToListAsync())
            .Where(p => ((int)p.Actions & approve) == approve).Select(p => p.UserId).ToList();
        return await _db.Users.AsNoTracking()
            .Where(u => u.Status == UserStatus.Active && (u.IsRootAdmin || roleIds.Contains(u.RoleId) || customIds.Contains(u.Id)))
            .Select(u => u.Id).ToListAsync();
    }
}
