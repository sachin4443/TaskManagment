using System.Threading.Channels;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;

namespace TodoReport.Api.Services.Email;

public record EmailJob(int LogId, IReadOnlyList<string> To, IReadOnlyList<string> Cc, string Subject, string HtmlBody);

public class EmailQueue
{
    private readonly Channel<EmailJob> _channel = Channel.CreateBounded<EmailJob>(new BoundedChannelOptions(5000)
    {
        FullMode = BoundedChannelFullMode.Wait
    });

    public ValueTask EnqueueAsync(EmailJob job, CancellationToken ct = default) => _channel.Writer.WriteAsync(job, ct);
    public IAsyncEnumerable<EmailJob> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}

/// <summary>Delivers queued emails in the background so HTTP requests are never blocked by SMTP.</summary>
public class EmailBackgroundSender : BackgroundService
{
    private readonly EmailQueue _queue;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<EmailBackgroundSender> _logger;

    public EmailBackgroundSender(EmailQueue queue, IServiceScopeFactory scopes, ILogger<EmailBackgroundSender> logger)
    {
        _queue = queue;
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var job in _queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var transport = scope.ServiceProvider.GetRequiredService<IEmailTransport>();
                var protector = scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>();
                var settings = await db.EmailSettings.AsNoTracking().FirstAsync(stoppingToken);
                var log = await db.EmailLogs.FindAsync(new object[] { job.LogId }, stoppingToken);
                try
                {
                    await transport.SendAsync(settings, EmailService.UnprotectPassword(protector, settings), job, stoppingToken);
                    if (log != null) { log.Status = EmailLogStatus.Sent; log.SentAt = DateTime.UtcNow; }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "Failed to send email {LogId}", job.LogId);
                    if (log != null) { log.Status = EmailLogStatus.Failed; log.Error = Truncate(ex.Message, 2000); }
                }
                await db.SaveChangesAsync(stoppingToken);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Email worker error");
            }
        }
    }

    private static string Truncate(string s, int max) => s.Length > max ? s[..max] : s;
}
