using TodoReport.Api.Domain;

namespace TodoReport.Api.Services;

public static class TaskEmailModel
{
    public static Dictionary<string, string?> Build(TaskItem task, User recipient, string baseUrl, AppOptions app) => new()
    {
        ["Name"] = recipient.Name,
        ["UserName"] = recipient.UserName,
        ["Email"] = recipient.Email,
        ["TaskId"] = task.Id.ToString(),
        ["TaskTitle"] = task.Title,
        ["TaskUrl"] = $"{baseUrl}/tasks/{task.Id}",
        ["Priority"] = task.Priority.ToString(),
        ["Status"] = StatusLabel(task.Status),
        ["DueDate"] = app.FormatDate(task.DueDate),
        ["Progress"] = task.Progress.ToString(),
    };

    public static string StatusLabel(TaskItemStatus s) => s switch
    {
        TaskItemStatus.InProgress => "In Progress",
        TaskItemStatus.OnHold => "On Hold",
        TaskItemStatus.InReview => "In Review",
        _ => s.ToString()
    };
}
