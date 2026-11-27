using System.Net.Mail;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;

namespace TodoReport.Api.Services.Email;

public class EmailService
{
    private const string ProtectorPurpose = "TodoReport.EmailSettings.SmtpPassword.v1";

    private readonly AppDbContext _db;
    private readonly EmailQueue _queue;
    private readonly IEmailTransport _transport;
    private readonly IDataProtectionProvider _protection;
    private readonly IHttpContextAccessor _http;
    private readonly ILogger<EmailService> _logger;
    private readonly IHostEnvironment _env;

    public EmailService(AppDbContext db, EmailQueue queue, IEmailTransport transport, IDataProtectionProvider protection,
        IHttpContextAccessor http, ILogger<EmailService> logger, IHostEnvironment env)
    {
        _db = db;
        _queue = queue;
        _transport = transport;
        _protection = protection;
        _http = http;
        _logger = logger;
        _env = env;
    }

    public static string? UnprotectPassword(IDataProtectionProvider provider, EmailSettings s)
    {
        if (string.IsNullOrEmpty(s.SmtpPasswordProtected)) return null;
        try { return provider.CreateProtector(ProtectorPurpose).Unprotect(s.SmtpPasswordProtected); }
        catch { return null; }
    }

    public string ProtectPassword(string password) => _protection.CreateProtector(ProtectorPurpose).Protect(password);

    public async Task<EmailSettings> GetSettingsAsync() =>
        await _db.EmailSettings.AsNoTracking().FirstOrDefaultAsync() ?? new EmailSettings();

    /// <summary>Public base URL used to build links in emails.</summary>
    public async Task<string> GetBaseUrlAsync()
    {
        var s = await GetSettingsAsync();
        if (!string.IsNullOrWhiteSpace(s.PublicBaseUrl)) return s.PublicBaseUrl.TrimEnd('/');
        var req = _http.HttpContext?.Request;
        if (req != null)
        {
            // In development the SPA is served by Vite; links should point at the origin the browser uses.
            var origin = req.Headers.Origin.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(origin)) return origin.TrimEnd('/');
            return $"{req.Scheme}://{req.Host}";
        }
        return "http://localhost:5000";
    }

    public static IEnumerable<string> SplitAddresses(string? list) =>
        (list ?? "").Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(IsValidEmail);

    public static bool IsValidEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 256) return false;
        try { return new MailAddress(value).Address.Equals(value, StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    /// <summary>
    /// Renders and queues an email for an event. Respects the global switch and the per-event switch.
    /// Never throws for delivery problems: failures are recorded in the email log.
    /// </summary>
    public async Task SendEventAsync(string eventKey, IEnumerable<string> to, IDictionary<string, string?> model,
        bool includeAdminRecipients = false)
    {
        try
        {
            var settings = await GetSettingsAsync();
            var template = await _db.EmailTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.EventKey == eventKey);
            var siteName = await _db.SiteSettings.AsNoTracking().Select(s => s.AppName).FirstOrDefaultAsync() ?? "ToDo Report";

            var values = new Dictionary<string, string?>(model, StringComparer.OrdinalIgnoreCase)
            {
                ["AppName"] = siteName,
                ["AppUrl"] = await GetBaseUrlAsync()
            };

            var recipients = to.Where(IsValidEmail).ToList();
            if (template != null) recipients.AddRange(SplitAddresses(template.ExtraRecipients));
            if (includeAdminRecipients) recipients.AddRange(SplitAddresses(settings.AdminRecipients));
            recipients = recipients.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            var cc = SplitAddresses(settings.DefaultCc).Concat(SplitAddresses(template?.Cc))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(c => !recipients.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();

            var def = EmailEvents.Find(eventKey);
            var subject = TemplateRenderer.Render(template?.Subject ?? def?.DefaultSubject ?? eventKey, values, false);
            var body = TemplateRenderer.Render(template?.Body ?? def?.DefaultBody ?? "", values, true);

            string? skipReason = null;
            if (!settings.Enabled) skipReason = "Email delivery is disabled.";
            else if (template is { IsEnabled: false }) skipReason = "This email event is disabled.";
            else if (recipients.Count == 0) skipReason = "No valid recipients.";

            var log = new EmailLog
            {
                EventKey = eventKey,
                To = Truncate(string.Join(", ", recipients), 2000),
                Cc = cc.Count == 0 ? null : Truncate(string.Join(", ", cc), 2000),
                Subject = Truncate(subject, 300),
                Status = skipReason is null ? EmailLogStatus.Queued : EmailLogStatus.Skipped,
                Error = skipReason,
                CreatedAt = DateTime.UtcNow
            };
            _db.EmailLogs.Add(log);
            await _db.SaveChangesAsync();

            if (skipReason != null)
            {
                if (_env.IsDevelopment())
                    _logger.LogInformation("Email '{Event}' to {To} not sent ({Reason}). Subject: {Subject}\n{Body}",
                        eventKey, log.To, skipReason, subject, body);
                return;
            }

            await _queue.EnqueueAsync(new EmailJob(log.Id, recipients, cc, subject, body));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not queue email for event {Event}", eventKey);
        }
    }

    /// <summary>Sends a test email synchronously using the stored settings and returns an error message, if any.</summary>
    public async Task<string?> SendTestAsync(string to)
    {
        var settings = await GetSettingsAsync();
        var siteName = await _db.SiteSettings.AsNoTracking().Select(s => s.AppName).FirstOrDefaultAsync() ?? "ToDo Report";
        var log = new EmailLog { EventKey = "Test", To = to, Subject = $"{siteName}: test email", Status = EmailLogStatus.Queued };
        _db.EmailLogs.Add(log);
        try
        {
            await _transport.SendAsync(settings, UnprotectPassword(_protection, settings),
                new EmailJob(0, new[] { to }, Array.Empty<string>(), log.Subject,
                    $"<p>This is a test email from <b>{System.Net.WebUtility.HtmlEncode(siteName)}</b>. Your SMTP settings work.</p>"),
                CancellationToken.None);
            log.Status = EmailLogStatus.Sent;
            log.SentAt = DateTime.UtcNow;
            return null;
        }
        catch (Exception ex)
        {
            log.Status = EmailLogStatus.Failed;
            log.Error = Truncate(ex.Message, 2000);
            return ex.Message;
        }
        finally
        {
            await _db.SaveChangesAsync();
        }
    }

    private static string Truncate(string s, int max) => s.Length > max ? s[..max] : s;
}
