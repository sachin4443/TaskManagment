using System.Net;
using System.Text.RegularExpressions;

namespace TodoReport.Api.Services.Email;

/// <summary>Replaces {{Placeholder}} tokens. Values are HTML-encoded in bodies to prevent injection.</summary>
public static partial class TemplateRenderer
{
    [GeneratedRegex(@"\{\{\s*([A-Za-z0-9_]+)\s*\}\}")]
    private static partial Regex Token();

    public static string Render(string template, IReadOnlyDictionary<string, string?> model, bool htmlEncode)
    {
        if (string.IsNullOrEmpty(template)) return "";
        return Token().Replace(template, m =>
        {
            var key = m.Groups[1].Value;
            if (!model.TryGetValue(key, out var value)) return "";
            value ??= "";
            if (!htmlEncode) return value.Replace("\r", " ").Replace("\n", " ");
            // Keep newlines readable in HTML bodies.
            return WebUtility.HtmlEncode(value).Replace("\n", "<br/>");
        });
    }
}
