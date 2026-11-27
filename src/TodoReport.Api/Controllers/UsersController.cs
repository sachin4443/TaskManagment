using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Contracts;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;
using TodoReport.Api.Infrastructure;
using TodoReport.Api.Services;
using TodoReport.Api.Services.Email;

namespace TodoReport.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/users")]
public class UsersController : ControllerBase
{
    private const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private readonly AppDbContext _db;
    private readonly CurrentUser _current;
    private readonly PasswordService _passwords;
    private readonly AuditService _audit;
    private readonly EmailService _email;
    private readonly RoleGuard _guard;
    private readonly PasswordResetService _resets;
    private readonly UserImportService _import;
    private readonly NotificationService _notifications;

    public UsersController(AppDbContext db, CurrentUser current, PasswordService passwords, AuditService audit,
        EmailService email, RoleGuard guard, PasswordResetService resets, UserImportService import,
        NotificationService notifications)
    {
        _db = db;
        _current = current;
        _passwords = passwords;
        _audit = audit;
        _email = email;
        _guard = guard;
        _resets = resets;
        _import = import;
        _notifications = notifications;
    }

    private IQueryable<User> Filter(UserQuery q)
    {
        var users = _db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var s = $"%{q.Search.Trim().ToLower()}%";
            users = users.Where(u => EF.Functions.Like(u.Name.ToLower(), s) || EF.Functions.Like(u.UserName, s)
                                     || EF.Functions.Like(u.Email, s) || (u.Mobile != null && EF.Functions.Like(u.Mobile, s)));
        }
        if (q.Status != null) users = users.Where(u => u.Status == q.Status);
        if (q.TeamId != null) users = q.TeamId == 0 ? users.Where(u => u.TeamId == null) : users.Where(u => u.TeamId == q.TeamId);
        if (q.RoleId != null) users = users.Where(u => u.RoleId == q.RoleId);
        return users;
    }

    [HttpGet]
    [RequirePermission(AppModules.Users, PermissionAction.View)]
    public async Task<PagedResult<UserDto>> List([FromQuery] UserQuery q)
    {
        q.PageSize = Math.Clamp(q.PageSize, 1, 200);
        q.Page = Math.Max(1, q.Page);
        var users = Filter(q);
        var total = await users.CountAsync();
        var items = await users.OrderBy(u => u.Status == UserStatus.Pending ? 0 : 1).ThenBy(u => u.Name)
            .Skip((q.Page - 1) * q.PageSize).Take(q.PageSize).ToDto().ToListAsync();
        return new PagedResult<UserDto>(items, total, q.Page, q.PageSize);
    }

    [HttpGet("counts")]
    [RequirePermission(AppModules.Users, PermissionAction.View)]
    public async Task<Dictionary<string, int>> Counts()
    {
        var counts = await _db.Users.GroupBy(u => u.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        return Enum.GetValues<UserStatus>().ToDictionary(s => s.ToString(), s => counts.FirstOrDefault(c => c.Key == s)?.Count ?? 0);
    }

    [HttpGet("{id:int}")]
    [RequirePermission(AppModules.Users, PermissionAction.View)]
    public async Task<UserDto> Get(int id) =>
        await _db.Users.AsNoTracking().Where(u => u.Id == id).ToDto().FirstOrDefaultAsync() ?? throw AppException.NotFound("User");

    [HttpPost]
    [RequirePermission(AppModules.Users, PermissionAction.Add)]
    public async Task<ActionResult<UserDto>> Create(CreateUserRequest req)
    {
        var userName = Mapping.NormalizeUserName(req.UserName);
        var email = Mapping.NormalizeEmail(req.Email);
        var mobile = Mapping.NormalizeMobile(req.Mobile);
        if (!UserImportService.UserNameRegex().IsMatch(userName)) throw new AppException("User ID must be 3-64 characters (letters, digits, . _ -).");
        if (!EmailService.IsValidEmail(email)) throw new AppException("Email is not valid.");
        if (mobile != null && !UserImportService.MobileRegex().IsMatch(mobile)) throw new AppException("Mobile number is not valid.");
        if (await _db.Users.AnyAsync(u => u.UserName == userName)) throw AppException.Conflict("This User ID is already taken.");
        if (await _db.Users.AnyAsync(u => u.Email == email)) throw AppException.Conflict("A user with this email already exists.");
        await _guard.EnsureCanAssignRoleAsync(req.RoleId);
        if (req.TeamId != null && !await _db.Teams.AnyAsync(t => t.Id == req.TeamId)) throw new AppException("Team does not exist.");
        var hasPassword = !string.IsNullOrWhiteSpace(req.Password);
        if (hasPassword) PasswordService.EnsureValid(req.Password);

        var user = new User
        {
            UserName = userName, Name = req.Name.Trim(), Email = email, Mobile = mobile, TeamId = req.TeamId,
            RoleId = req.RoleId, Status = UserStatus.Active, ApprovedById = _current.RequiredId, ApprovedAt = DateTime.UtcNow
        };
        user.PasswordHash = _passwords.Hash(user, hasPassword ? req.Password! : PasswordService.GenerateRandom());
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.UserCreated, "User", user.Id, $"Created user {user.UserName}");
        if (req.SendWelcomeEmail) await SendAccountCreatedAsync(user);
        return CreatedAtAction(nameof(Get), new { id = user.Id }, await Get(user.Id));
    }

    [HttpPut("{id:int}")]
    [RequirePermission(AppModules.Users, PermissionAction.Edit)]
    public async Task<UserDto> Update(int id, UpdateUserRequest req)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id) ?? throw AppException.NotFound("User");
        await _guard.EnsureCanManageAsync(user);
        var email = Mapping.NormalizeEmail(req.Email);
        var mobile = Mapping.NormalizeMobile(req.Mobile);
        if (!EmailService.IsValidEmail(email)) throw new AppException("Email is not valid.");
        if (mobile != null && !UserImportService.MobileRegex().IsMatch(mobile)) throw new AppException("Mobile number is not valid.");
        if (await _db.Users.AnyAsync(u => u.Email == email && u.Id != id)) throw AppException.Conflict("A user with this email already exists.");
        if (req.TeamId != null && !await _db.Teams.AnyAsync(t => t.Id == req.TeamId)) throw new AppException("Team does not exist.");
        if (req.RoleId != user.RoleId)
        {
            if (user.IsRootAdmin) throw new AppException("The Root Admin's role cannot be changed.");
            await _guard.EnsureCanAssignRoleAsync(req.RoleId);
            user.SecurityStamp = Guid.NewGuid().ToString("N");
        }

        var changes = new List<string>();
        if (user.Name != req.Name.Trim()) changes.Add("name");
        if (user.Email != email) changes.Add("email");
        if (user.Mobile != mobile) changes.Add("mobile");
        if (user.TeamId != req.TeamId) changes.Add("team");
        if (user.RoleId != req.RoleId) changes.Add("role");
        user.Name = req.Name.Trim();
        user.Email = email;
        user.Mobile = mobile;
        user.TeamId = req.TeamId;
        user.RoleId = req.RoleId;
        user.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        if (changes.Count > 0) await _audit.LogAsync(AuditActions.UserUpdated, "User", id, $"Updated {string.Join(", ", changes)} of {user.UserName}");
        return await Get(id);
    }

    [HttpPost("{id:int}/approve")]
    [RequirePermission(AppModules.Users, PermissionAction.Approve)]
    public async Task<UserDto> Approve(int id)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id) ?? throw AppException.NotFound("User");
        if (user.Status is not (UserStatus.Pending or UserStatus.Rejected)) throw new AppException("Only pending or rejected users can be approved.");
        user.Status = UserStatus.Active;
        user.StatusReason = null;
        user.ApprovedById = _current.RequiredId;
        user.ApprovedAt = DateTime.UtcNow;
        user.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.UserApproved, "User", id, $"Approved {user.UserName}");
        await _email.SendEventAsync(EmailEvents.AccountApproved, new[] { user.Email }, new Dictionary<string, string?>
        {
            ["Name"] = user.Name, ["UserName"] = user.UserName, ["Email"] = user.Email,
            ["LoginUrl"] = $"{await _email.GetBaseUrlAsync()}/login"
        });
        return await Get(id);
    }

    [HttpPost("{id:int}/reject")]
    [RequirePermission(AppModules.Users, PermissionAction.Approve)]
    public async Task<UserDto> Reject(int id, StatusChangeRequest req)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id) ?? throw AppException.NotFound("User");
        if (user.Status != UserStatus.Pending) throw new AppException("Only pending registrations can be rejected.");
        user.Status = UserStatus.Rejected;
        user.StatusReason = req.Reason?.Trim();
        user.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.UserRejected, "User", id, $"Rejected {user.UserName}. {req.Reason}");
        await _email.SendEventAsync(EmailEvents.AccountRejected, new[] { user.Email }, new Dictionary<string, string?>
        {
            ["Name"] = user.Name, ["UserName"] = user.UserName, ["Email"] = user.Email, ["Reason"] = req.Reason ?? "Not specified"
        });
        return await Get(id);
    }

    [HttpPost("{id:int}/deactivate")]
    [RequirePermission(AppModules.Users, PermissionAction.Edit)]
    public async Task<UserDto> Deactivate(int id, StatusChangeRequest req)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id) ?? throw AppException.NotFound("User");
        if (user.Id == _current.RequiredId) throw new AppException("You cannot deactivate your own account.");
        if (user.IsRootAdmin) throw new AppException("The Root Admin cannot be deactivated.");
        await _guard.EnsureCanManageAsync(user);
        user.Status = UserStatus.Inactive;
        user.StatusReason = req.Reason?.Trim();
        user.SecurityStamp = Guid.NewGuid().ToString("N"); // ends active sessions immediately
        user.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.UserDeactivated, "User", id, $"Deactivated {user.UserName}. {req.Reason}");
        return await Get(id);
    }

    [HttpPost("{id:int}/activate")]
    [RequirePermission(AppModules.Users, PermissionAction.Edit)]
    public async Task<UserDto> Activate(int id)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id) ?? throw AppException.NotFound("User");
        if (user.Status != UserStatus.Inactive) throw new AppException("Only inactive users can be re-activated.");
        await _guard.EnsureCanManageAsync(user);
        user.Status = UserStatus.Active;
        user.StatusReason = null;
        user.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.UserActivated, "User", id, $"Activated {user.UserName}");
        return await Get(id);
    }

    [HttpPost("{id:int}/set-password")]
    [RequirePermission(AppModules.Users, PermissionAction.Edit)]
    public async Task<IActionResult> SetPassword(int id, AdminSetPasswordRequest req)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id) ?? throw AppException.NotFound("User");
        await _guard.EnsureCanManageAsync(user);
        PasswordService.EnsureValid(req.Password);
        user.PasswordHash = _passwords.Hash(user, req.Password);
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.LockoutEndUtc = null;
        user.FailedLoginCount = 0;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.PasswordReset, "User", id, $"Password set by administrator for {user.UserName}");
        return NoContent();
    }

    [HttpPost("{id:int}/send-reset-link")]
    [RequirePermission(AppModules.Users, PermissionAction.Edit)]
    public async Task<IActionResult> SendResetLink(int id)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id) ?? throw AppException.NotFound("User");
        await _guard.EnsureCanManageAsync(user);
        if (user.Status != UserStatus.Active) throw new AppException("User is not active.");
        await SendAccountCreatedAsync(user);
        return Ok(new { message = "A set-password link has been emailed to the user." });
    }

    [HttpDelete("{id:int}")]
    [RequirePermission(AppModules.Users, PermissionAction.Delete)]
    public async Task<IActionResult> Delete(int id)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id) ?? throw AppException.NotFound("User");
        if (user.IsRootAdmin || user.Id == _current.RequiredId) throw new AppException("This user cannot be deleted.");
        await _guard.EnsureCanManageAsync(user);
        var hasHistory = await _db.Tasks.AnyAsync(t => t.CreatedById == id)
                         || await _db.TaskComments.AnyAsync(c => c.UserId == id)
                         || await _db.TaskAttachments.AnyAsync(a => a.UploadedById == id);
        if (hasHistory)
            throw new AppException("This user has task history and cannot be deleted. Deactivate the account instead.");
        _db.Users.Remove(user);
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.UserDeleted, "User", id, $"Deleted {user.UserName}");
        return NoContent();
    }

    // ---- Custom (per-user) permissions: Root Admin only -------------------

    [HttpGet("{id:int}/permissions")]
    [RequirePermission(AppModules.Users, PermissionAction.View)]
    public async Task<UserPermissionsDto> GetPermissions(int id)
    {
        var user = await _db.Users.AsNoTracking().Include(u => u.Permissions).FirstOrDefaultAsync(u => u.Id == id)
                   ?? throw AppException.NotFound("User");
        var rolePerms = await _db.RolePermissions.AsNoTracking().Where(p => p.RoleId == user.RoleId).ToListAsync();
        return new UserPermissionsDto(Mapping.ToPermissionDict(rolePerms), Mapping.ToPermissionDict(user.Permissions));
    }

    [HttpPut("{id:int}/permissions")]
    [RootAdminOnly]
    public async Task<UserPermissionsDto> SetPermissions(int id, UserPermissionsRequest req)
    {
        var user = await _db.Users.Include(u => u.Permissions).FirstOrDefaultAsync(u => u.Id == id) ?? throw AppException.NotFound("User");
        if (user.IsRootAdmin) throw new AppException("The Root Admin already has every permission.");
        var parsed = Mapping.ParsePermissions(req.Permissions);
        _db.UserPermissions.RemoveRange(user.Permissions);
        foreach (var (module, actions) in parsed)
            _db.UserPermissions.Add(new UserPermission { UserId = id, Module = module, Actions = actions });
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.UserPermissionsChanged, "User", id,
            $"Custom permissions for {user.UserName}: " + string.Join("; ", parsed.Select(p => $"{p.Key}={p.Value}")));
        return await GetPermissions(id);
    }

    // ---- Excel import / export ---------------------------------------------

    [HttpGet("import/template")]
    [RequirePermission(AppModules.Users, PermissionAction.Add)]
    public async Task<IActionResult> ImportTemplate() =>
        File(await _import.BuildTemplateAsync(), XlsxType, "user-import-template.xlsx");

    [HttpPost("import/preview")]
    [RequirePermission(AppModules.Users, PermissionAction.Add)]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ImportPreview> ImportPreview(IFormFile file, [FromForm] bool createMissingTeams = false)
    {
        EnsureXlsx(file);
        await using var s = file.OpenReadStream();
        return await _import.ParseAndValidateAsync(s, createMissingTeams, _guard.CanAssignRoleAsync);
    }

    [HttpPost("import/error-report")]
    [RequirePermission(AppModules.Users, PermissionAction.Add)]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> ImportErrorReport(IFormFile file, [FromForm] bool createMissingTeams = false)
    {
        EnsureXlsx(file);
        await using var s = file.OpenReadStream();
        var preview = await _import.ParseAndValidateAsync(s, createMissingTeams, _guard.CanAssignRoleAsync);
        return File(UserImportService.BuildErrorReport(preview), XlsxType, "user-import-report.xlsx");
    }

    [HttpPost("import/commit")]
    [RequirePermission(AppModules.Users, PermissionAction.Add)]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ImportResultDto> ImportCommit(IFormFile file, [FromForm] bool createMissingTeams = false,
        [FromForm] bool sendWelcomeEmails = true)
    {
        EnsureXlsx(file);
        await using var s = file.OpenReadStream();
        var preview = await _import.ParseAndValidateAsync(s, createMissingTeams, _guard.CanAssignRoleAsync);
        if (preview.FileErrors.Count > 0 && preview.Rows.Count == 0) throw new AppException(string.Join(" ", preview.FileErrors));
        var created = await _import.ImportAsync(preview, _passwords, _current.RequiredId);
        await _audit.LogAsync(AuditActions.UserImported, "User", null,
            $"Imported {created.Count} user(s) from '{FileStorageService.SanitizeFileName(file.FileName)}'; skipped {preview.InvalidRows} invalid row(s).");
        if (sendWelcomeEmails)
            foreach (var u in created) await SendAccountCreatedAsync(u);
        return new ImportResultDto(created.Count, preview.InvalidRows, created.Select(u => u.UserName).ToList());
    }

    [HttpGet("export")]
    [RequirePermission(AppModules.Users, PermissionAction.Export)]
    public async Task<IActionResult> Export([FromQuery] UserQuery q)
    {
        var users = await Filter(q).OrderBy(u => u.Name).ToDto().ToListAsync();
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Users");
        ws.Cell(1, 1).InsertTable(users.Select(u => new
        {
            UserID = u.UserName, u.Name, u.Email, Mobile = u.Mobile ?? "", Team = u.TeamName ?? "", Role = u.IsRootAdmin ? "Root Admin" : u.RoleName,
            Status = u.Status.ToString(), Created = u.CreatedAt, LastLogin = u.LastLoginAt
        }), "Users");
        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        await _audit.LogAsync("User.Exported", "User", null, $"Exported {users.Count} user(s)");
        return File(ms.ToArray(), XlsxType, $"users-{DateTime.UtcNow:yyyyMMdd}.xlsx");
    }

    private static void EnsureXlsx(IFormFile? file)
    {
        if (file is null || file.Length == 0) throw new AppException("Please choose an Excel (.xlsx) file.");
        if (!Path.GetExtension(file.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            throw new AppException("Only .xlsx files are supported.");
    }

    private async Task SendAccountCreatedAsync(User user)
    {
        var token = await _resets.CreateTokenAsync(user, TimeSpan.FromHours(72));
        await _email.SendEventAsync(EmailEvents.AccountCreated, new[] { user.Email }, new Dictionary<string, string?>
        {
            ["Name"] = user.Name, ["UserName"] = user.UserName, ["Email"] = user.Email,
            ["SetPasswordUrl"] = $"{await _email.GetBaseUrlAsync()}/reset-password?token={Uri.EscapeDataString(token)}"
        });
    }
}
