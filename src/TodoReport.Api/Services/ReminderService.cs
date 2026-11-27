using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;
using TodoReport.Api.Services.Email;

namespace TodoReport.Api.Services;

/// <summary>Finds tasks with upcoming deadlines or that are overdue and notifies people (in-app + email).</summary>
public class ReminderProcessor
{
    private readonly AppDbContext _db;
    private readonly NotificationService _notifications;
    private readonly EmailService _email;
    private readonly AppOptions _app;

    public ReminderProcessor(AppDbContext db, NotificationService notifications, EmailService email, IOptions<AppOptions> app)
    {
        _db = db;
        _notifications = notifications;
        _email = email;
        _app = app.Value;
    }

    public record Result(int Reminders, int OverdueAlerts);

    public async Task<Result> RunAsync(DateTime nowUtc, CancellationToken ct = default)
    {
        var settings = await _db.EmailSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new EmailSettings();
        var baseUrl = await _email.GetBaseUrlAsync();
        int reminders = 0, overdue = 0;

        var open = _db.Tasks.Include(t => t.Assignee).Include(t => t.CreatedBy)
            .Where(t => !t.IsArchived && t.DueDate != null
                        && t.Status != TaskItemStatus.Completed && t.Status != TaskItemStatus.Cancelled);

        if (settings.RemindersEnabled)
        {
            var horizon = nowUtc.AddDays(Math.Max(0, settings.ReminderDaysBefore));
            var repeatBefore = nowUtc.AddHours(-Math.Max(1, settings.ReminderRepeatHours));
            var due = await open.Where(t => t.AssigneeId != null && t.DueDate > nowUtc && t.DueDate <= horizon
                                            && (t.LastReminderAt == null || t.LastReminderAt <= repeatBefore))
                .ToListAsync(ct);
            foreach (var t in due)
            {
                t.LastReminderAt = nowUtc;
                _notifications.Add(t.AssigneeId!.Value, "Upcoming deadline",
                    $"Task #{t.Id} \"{t.Title}\" is due {_app.FormatDate(t.DueDate)}.", NotificationType.DeadlineUpcoming, t.Id);
                reminders++;
            }
            await _db.SaveChangesAsync(ct);
            foreach (var t in due.Where(t => t.Assignee is { Status: UserStatus.Active }))
                await _email.SendEventAsync(EmailEvents.DeadlineReminder, new[] { t.Assignee!.Email },
                    TaskEmailModel.Build(t, t.Assignee!, baseUrl, _app));
        }

        if (settings.OverdueAlertsEnabled)
        {
            var repeatBefore = nowUtc.AddHours(-Math.Max(1, settings.OverdueRepeatHours));
            var late = await open.Where(t => t.DueDate < nowUtc
                                             && (t.LastOverdueAlertAt == null || t.LastOverdueAlertAt <= repeatBefore))
                .ToListAsync(ct);
            foreach (var t in late)
            {
                t.LastOverdueAlertAt = nowUtc;
                var people = new List<int> { t.CreatedById };
                if (t.AssigneeId != null) people.Add(t.AssigneeId.Value);
                _notifications.Add(people, "Task overdue",
                    $"Task #{t.Id} \"{t.Title}\" was due {_app.FormatDate(t.DueDate)}.", NotificationType.Overdue, t.Id);
                overdue++;
            }
            await _db.SaveChangesAsync(ct);
            foreach (var t in late)
            {
                var recipients = new[] { t.Assignee, t.CreatedBy }
                    .Where(u => u is { Status: UserStatus.Active }).DistinctBy(u => u!.Id).ToList();
                foreach (var u in recipients)
                    await _email.SendEventAsync(EmailEvents.OverdueAlert, new[] { u!.Email },
                        TaskEmailModel.Build(t, u, baseUrl, _app));
            }
        }

        return new Result(reminders, overdue);
    }
}

public class ReminderBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<ReminderBackgroundService> _logger;
    private readonly ReminderOptions _options;

    public ReminderBackgroundService(IServiceScopeFactory scopes, ILogger<ReminderBackgroundService> logger,
        IOptions<ReminderOptions> options)
    {
        _scopes = scopes;
        _logger = logger;
        _options = options.Value;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled) return;
        // Give the app time to finish migrations on startup.
        try { await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken); } catch (OperationCanceledException) { return; }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, _options.IntervalMinutes)));
        do
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var processor = scope.ServiceProvider.GetRequiredService<ReminderProcessor>();
                var r = await processor.RunAsync(DateTime.UtcNow, stoppingToken);
                if (r.Reminders + r.OverdueAlerts > 0)
                    _logger.LogInformation("Reminders sent: {Reminders}, overdue alerts: {Overdue}", r.Reminders, r.OverdueAlerts);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Reminder run failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
