namespace TodoReport.Api.Infrastructure;

public class StorageOptions
{
    /// <summary>Root folder for runtime data (uploads, keys). Relative paths resolve against the content root.</summary>
    public string Root { get; set; } = "App_Data";
    public long MaxUploadBytes { get; set; } = 25 * 1024 * 1024;

    /// <summary>Executable / script extensions that are always rejected.</summary>
    public string[] BlockedExtensions { get; set; } =
    {
        ".exe", ".dll", ".bat", ".cmd", ".com", ".msi", ".msp", ".scr", ".pif", ".cpl", ".sh", ".bash",
        ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".hta", ".jar", ".app",
        ".php", ".asp", ".aspx", ".jsp", ".cgi", ".py", ".pl", ".rb", ".reg", ".lnk", ".html", ".htm", ".svg"
    };

    public string ResolvedRoot { get; set; } = "";
    public string UploadsPath => Path.Combine(ResolvedRoot, "uploads");
    public string BrandingPath => Path.Combine(ResolvedRoot, "branding");
    public string KeysPath => Path.Combine(ResolvedRoot, "keys");
}
