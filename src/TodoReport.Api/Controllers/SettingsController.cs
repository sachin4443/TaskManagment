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
[Route("api/settings/site")]
public class SiteSettingsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly FileStorageService _files;
    private readonly AuditService _audit;

    public SiteSettingsController(AppDbContext db, FileStorageService files, AuditService audit)
    {
        _db = db;
        _files = files;
        _audit = audit;
    }

    private async Task<SiteSettings> Load() => await _db.SiteSettings.FirstAsync();

    private static SiteSettingsDto ToDto(SiteSettings s) =>
        new(s.AppName, s.FooterText, s.LogoFile != null, s.FaviconFile != null, s.AllowSelfRegistration, s.UpdatedAt);

    /// <summary>Public branding info (needed on the login page).</summary>
    [HttpGet]
    public async Task<SiteSettingsDto> Get() => ToDto(await Load());

    [HttpGet("logo")]
    [ResponseCache(Duration = 300)]
    public async Task<IActionResult> Logo() => await Serve((await Load()).LogoFile, (await Load()).LogoContentType);

    [HttpGet("favicon")]
    [ResponseCache(Duration = 300)]
    public async Task<IActionResult> Favicon() => await Serve((await Load()).FaviconFile, (await Load()).FaviconContentType);

    private Task<IActionResult> Serve(string? file, string? type)
    {
        var path = _files.GetBrandingPath(file);
        if (path is null || !System.IO.File.Exists(path)) return Task.FromResult<IActionResult>(NotFound());
        return Task.FromResult<IActionResult>(PhysicalFile(path, type ?? "application/octet-stream"));
    }

    [Authorize]
    [HttpPut]
    [RequirePermission(AppModules.SiteSettings, PermissionAction.Edit)]
    public async Task<SiteSettingsDto> Update(SiteSettingsRequest req)
    {
        var s = await Load();
        s.AppName = req.AppName.Trim();
        s.FooterText = req.FooterText?.Trim() ?? "";
        s.AllowSelfRegistration = req.AllowSelfRegistration;
        s.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.SiteSettingsUpdated, "SiteSettings", 1, $"Name='{s.AppName}', self-registration={s.AllowSelfRegistration}");
        return ToDto(s);
    }

    [Authorize]
    [HttpPost("logo")]
    [RequirePermission(AppModules.SiteSettings, PermissionAction.Edit)]
    [RequestSizeLimit(3 * 1024 * 1024)]
    public async Task<SiteSettingsDto> UploadLogo(IFormFile file) => await Upload(file, isLogo: true);

    [Authorize]
    [HttpPost("favicon")]
    [RequirePermission(AppModules.SiteSettings, PermissionAction.Edit)]
    [RequestSizeLimit(3 * 1024 * 1024)]
    public async Task<SiteSettingsDto> UploadFavicon(IFormFile file) => await Upload(file, isLogo: false);

    [Authorize]
    [HttpDelete("logo")]
    [RequirePermission(AppModules.SiteSettings, PermissionAction.Edit)]
    public async Task<SiteSettingsDto> RemoveLogo() => await Remove(isLogo: true);

    [Authorize]
    [HttpDelete("favicon")]
    [RequirePermission(AppModules.SiteSettings, PermissionAction.Edit)]
    public async Task<SiteSettingsDto> RemoveFavicon() => await Remove(isLogo: false);

    private async Task<SiteSettingsDto> Upload(IFormFile? file, bool isLogo)
    {
        if (file is null) throw new AppException("Please choose an image.");
        var s = await Load();
        var (stored, type) = await _files.SaveBrandingAsync(file, isLogo ? "logo" : "favicon", isLogo ? 2 * 1024 * 1024 : 512 * 1024);
        if (isLogo) { _files.DeleteBranding(s.LogoFile); s.LogoFile = stored; s.LogoContentType = type; }
        else { _files.DeleteBranding(s.FaviconFile); s.FaviconFile = stored; s.FaviconContentType = type; }
        s.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.SiteSettingsUpdated, "SiteSettings", 1, isLogo ? "Logo updated" : "Favicon updated");
        return ToDto(s);
    }

    private async Task<SiteSettingsDto> Remove(bool isLogo)
    {
        var s = await Load();
        if (isLogo) { _files.DeleteBranding(s.LogoFile); s.LogoFile = null; s.LogoContentType = null; }
        else { _files.DeleteBranding(s.FaviconFile); s.FaviconFile = null; s.FaviconContentType = null; }
        s.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.SiteSettingsUpdated, "SiteSettings", 1, isLogo ? "Logo removed" : "Favicon removed");
        return ToDto(s);
    }
}

[ApiController]
[Authorize]
[Route("api/settings/email")]
public class EmailSettingsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly EmailService _email;
    private readonly AuditService _audit;

    public EmailSettingsController(AppDbContext db, EmailService email, AuditService audit)
    {
        _db = db;
        _email = email;
        _audit = audit;
    }

    private static EmailSettingsDto ToDto(EmailSettings s) => new(s.Enabled, s.SmtpHost, s.SmtpPort, s.Security,
        s.SmtpUserName, !string.IsNullOrEmpty(s.SmtpPasswordProtected), s.SenderName, s.SenderEmail, s.ReplyToEmail,
        s.AdminRecipients, s.DefaultCc, s.PublicBaseUrl, s.RemindersEnabled, s.ReminderDaysBefore, s.ReminderRepeatHours,
        s.OverdueAlertsEnabled, s.OverdueRepeatHours);

    [HttpGet]
    [RequirePermission(AppModules.EmailSettings, PermissionAction.View)]
    public async Task<EmailSettingsDto> Get() => ToDto(await _db.EmailSettings.AsNoTracking().FirstAsync());

    [HttpPut]
    [RequirePermission(AppModules.EmailSettings, PermissionAction.Edit)]
    public async Task<EmailSettingsDto> Update(EmailSettingsRequest req)
    {
        foreach (var (label, list) in new[] { ("Admin recipients", req.AdminRecipients), ("Default CC", req.DefaultCc) })
            ValidateList(label, list);
        if (req.Enabled && (string.IsNullOrWhiteSpace(req.SmtpHost) || string.IsNullOrWhiteSpace(req.SenderEmail)))
            throw new AppException("SMTP host and sender email are required to enable email delivery.");

        var s = await _db.EmailSettings.FirstAsync();
        s.Enabled = req.Enabled;
        s.SmtpHost = req.SmtpHost?.Trim();
        s.SmtpPort = req.SmtpPort;
        s.Security = req.Security;
        s.SmtpUserName = string.IsNullOrWhiteSpace(req.SmtpUserName) ? null : req.SmtpUserName.Trim();
        if (req.SmtpPassword != null)
            s.SmtpPasswordProtected = req.SmtpPassword.Length == 0 ? null : _email.ProtectPassword(req.SmtpPassword);
        s.SenderName = req.SenderName.Trim();
        s.SenderEmail = req.SenderEmail?.Trim();
        s.ReplyToEmail = string.IsNullOrWhiteSpace(req.ReplyToEmail) ? null : req.ReplyToEmail.Trim();
        s.AdminRecipients = req.AdminRecipients?.Trim();
        s.DefaultCc = req.DefaultCc?.Trim();
        s.PublicBaseUrl = string.IsNullOrWhiteSpace(req.PublicBaseUrl) ? null : req.PublicBaseUrl.Trim().TrimEnd('/');
        s.RemindersEnabled = req.RemindersEnabled;
        s.ReminderDaysBefore = req.ReminderDaysBefore;
        s.ReminderRepeatHours = req.ReminderRepeatHours;
        s.OverdueAlertsEnabled = req.OverdueAlertsEnabled;
        s.OverdueRepeatHours = req.OverdueRepeatHours;
        s.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.EmailSettingsUpdated, "EmailSettings", 1,
            $"Enabled={s.Enabled}, host={s.SmtpHost}:{s.SmtpPort}, sender={s.SenderEmail}, password {(req.SmtpPassword == null ? "unchanged" : "changed")}");
        return ToDto(s);
    }

    [HttpPost("test")]
    [RequirePermission(AppModules.EmailSettings, PermissionAction.Edit)]
    public async Task<IActionResult> Test(TestEmailRequest req)
    {
        var error = await _email.SendTestAsync(req.To.Trim());
        if (error != null) throw new AppException($"Test email failed: {error}");
        return Ok(new { message = $"Test email sent to {req.To}." });
    }

    [HttpGet("templates")]
    [RequirePermission(AppModules.EmailSettings, PermissionAction.View)]
    public async Task<List<EmailTemplateDto>> Templates()
    {
        var list = await _db.EmailTemplates.AsNoTracking().ToListAsync();
        return EmailEvents.All.Select(def =>
        {
            var t = list.FirstOrDefault(x => x.EventKey == def.Key);
            return new EmailTemplateDto(t?.Id ?? 0, def.Key, def.Name, def.Description, t?.IsEnabled ?? true,
                t?.Subject ?? def.DefaultSubject, t?.Body ?? def.DefaultBody, t?.ExtraRecipients, t?.Cc, def.Placeholders, t?.UpdatedAt);
        }).ToList();
    }

    [HttpPut("templates/{eventKey}")]
    [RequirePermission(AppModules.EmailSettings, PermissionAction.Edit)]
    public async Task<EmailTemplateDto> UpdateTemplate(string eventKey, EmailTemplateRequest req)
    {
        var def = EmailEvents.Find(eventKey) ?? throw AppException.NotFound("Email event");
        ValidateList("Additional recipients", req.ExtraRecipients);
        ValidateList("CC", req.Cc);
        var t = await _db.EmailTemplates.FirstOrDefaultAsync(x => x.EventKey == eventKey);
        if (t is null) { t = new EmailTemplate { EventKey = eventKey, Name = def.Name }; _db.EmailTemplates.Add(t); }
        t.IsEnabled = req.IsEnabled;
        t.Subject = req.Subject;
        t.Body = req.Body;
        t.ExtraRecipients = req.ExtraRecipients?.Trim();
        t.Cc = req.Cc?.Trim();
        t.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _audit.LogAsync(AuditActions.EmailTemplateUpdated, "EmailTemplate", eventKey, $"Enabled={t.IsEnabled}");
        return (await Templates()).First(x => x.EventKey == eventKey);
    }

    [HttpPost("templates/{eventKey}/reset")]
    [RequirePermission(AppModules.EmailSettings, PermissionAction.Edit)]
    public async Task<EmailTemplateDto> ResetTemplate(string eventKey)
    {
        var def = EmailEvents.Find(eventKey) ?? throw AppException.NotFound("Email event");
        var t = await _db.EmailTemplates.FirstOrDefaultAsync(x => x.EventKey == eventKey);
        if (t != null)
        {
            t.Subject = def.DefaultSubject;
            t.Body = def.DefaultBody;
            t.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }
        await _audit.LogAsync(AuditActions.EmailTemplateUpdated, "EmailTemplate", eventKey, "Reset to default");
        return (await Templates()).First(x => x.EventKey == eventKey);
    }

    [HttpGet("logs")]
    [RequirePermission(AppModules.EmailSettings, PermissionAction.View)]
    public async Task<PagedResult<EmailLogDto>> Logs([FromQuery] int page = 1, [FromQuery] int pageSize = 25, [FromQuery] string? status = null)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        page = Math.Max(1, page);
        var q = _db.EmailLogs.AsNoTracking();
        if (Enum.TryParse<EmailLogStatus>(status, true, out var st)) q = q.Where(l => l.Status == st);
        var total = await q.CountAsync();
        var items = await q.OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(l => new EmailLogDto(l.Id, l.EventKey, l.To, l.Cc, l.Subject, l.Status.ToString(), l.Error, l.CreatedAt, l.SentAt))
            .ToListAsync();
        return new PagedResult<EmailLogDto>(items, total, page, pageSize);
    }

    private static void ValidateList(string label, string? list)
    {
        var bad = (list ?? "").Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(e => !EmailService.IsValidEmail(e)).ToList();
        if (bad.Count > 0) throw new AppException($"{label} contains invalid email address(es): {string.Join(", ", bad)}");
    }
}
