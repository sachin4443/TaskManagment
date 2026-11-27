namespace TodoReport.Api.Services;

public class AppOptions
{
    /// <summary>IANA/Windows time zone used to format dates in emails (e.g. "Asia/Kolkata"). Defaults to UTC.</summary>
    public string DisplayTimeZone { get; set; } = "UTC";

    public string FormatDate(DateTime? utc)
    {
        if (utc is null) return "-";
        TimeZoneInfo tz;
        try { tz = TimeZoneInfo.FindSystemTimeZoneById(DisplayTimeZone); }
        catch { tz = TimeZoneInfo.Utc; }
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc.Value, DateTimeKind.Utc), tz);
        return $"{local:dd MMM yyyy HH:mm} ({(tz.Id == "UTC" ? "UTC" : tz.Id)})";
    }
}

public class ReminderOptions
{
    public bool Enabled { get; set; } = true;
    public int IntervalMinutes { get; set; } = 15;
}
