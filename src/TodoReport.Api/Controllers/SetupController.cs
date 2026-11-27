using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Contracts;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;
using TodoReport.Api.Infrastructure;
using TodoReport.Api.Services;

namespace TodoReport.Api.Controllers;

/// <summary>First-run wizard: creates the Root Admin when none exists. Disabled afterwards.</summary>
[ApiController]
[Route("api/setup")]
public class SetupController : ControllerBase
{
    private static readonly SemaphoreSlim Lock = new(1, 1);
    private readonly AppDbContext _db;
    private readonly PasswordService _passwords;
    private readonly TokenService _tokens;
    private readonly AuditService _audit;

    public SetupController(AppDbContext db, PasswordService passwords, TokenService tokens, AuditService audit)
    {
        _db = db;
        _passwords = passwords;
        _tokens = tokens;
        _audit = audit;
    }

    [HttpGet("status")]
    public async Task<SetupStatusDto> Status()
    {
        var needs = !await _db.Users.AnyAsync(u => u.IsRootAdmin);
        var name = await _db.SiteSettings.Select(s => s.AppName).FirstOrDefaultAsync() ?? "ToDo Report";
        return new SetupStatusDto(needs, name);
    }

    [HttpPost]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<LoginResponse>> Create(SetupRequest req)
    {
        if (!UserImportService.UserNameRegex().IsMatch(req.UserName.Trim()))
            throw new AppException("User ID must be 3-64 characters (letters, digits, . _ -).");
        PasswordService.EnsureValid(req.Password);

        await Lock.WaitAsync();
        try
        {
            if (await _db.Users.AnyAsync(u => u.IsRootAdmin))
                throw AppException.Conflict("Setup has already been completed.");

            var userName = Mapping.NormalizeUserName(req.UserName);
            var email = Mapping.NormalizeEmail(req.Email);
            if (await _db.Users.AnyAsync(u => u.UserName == userName || u.Email == email))
                throw AppException.Conflict("A user with this User ID or email already exists.");

            var adminRole = await _db.Roles.FirstAsync(r => r.Name == SystemRoles.Admin);
            var user = new User
            {
                UserName = userName,
                Name = req.Name.Trim(),
                Email = email,
                RoleId = adminRole.Id,
                IsRootAdmin = true,
                Status = UserStatus.Active,
                ApprovedAt = DateTime.UtcNow,
                LastLoginAt = DateTime.UtcNow
            };
            user.PasswordHash = _passwords.Hash(user, req.Password);
            _db.Users.Add(user);
            await _db.SaveChangesAsync();
            await _audit.LogAsync(AuditActions.Setup, "User", user.Id, $"Root Admin '{user.UserName}' created via setup wizard", user);

            var (token, exp) = _tokens.Create(user);
            return Ok(new LoginResponse(token, exp, await Mapping.BuildMeAsync(_db, user)));
        }
        finally
        {
            Lock.Release();
        }
    }
}
