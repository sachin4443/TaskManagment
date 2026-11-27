using TodoReport.Api.Data;
using TodoReport.Api.Domain;

namespace TodoReport.Api.Services;

public class NotificationService
{
    private readonly AppDbContext _db;
    public NotificationService(AppDbContext db) => _db = db;

    /// <summary>Queues in-app notifications on the context (caller saves).</summary>
    public void Add(IEnumerable<int> userIds, string title, string message, NotificationType type, int? taskId = null)
    {
        foreach (var id in userIds.Distinct())
        {
            _db.Notifications.Add(new Notification
            {
                UserId = id,
                Title = Trim(title, 200),
                Message = Trim(message, 1000),
                Type = type,
                TaskId = taskId,
                CreatedAt = DateTime.UtcNow
            });
        }
    }

    public void Add(int userId, string title, string message, NotificationType type, int? taskId = null) =>
        Add(new[] { userId }, title, message, type, taskId);

    private static string Trim(string s, int max) => s.Length > max ? s[..max] : s;
}
