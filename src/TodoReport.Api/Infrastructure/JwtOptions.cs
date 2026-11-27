using System.Security.Cryptography;

namespace TodoReport.Api.Infrastructure;

public class JwtOptions
{
    public string Issuer { get; set; } = "TodoReport";
    public string Audience { get; set; } = "TodoReport";
    /// <summary>Optional Base64 or plain signing key (>= 32 bytes). If empty, a random key is generated and persisted under App_Data/keys.</summary>
    public string? Key { get; set; }
    public int ExpiryMinutes { get; set; } = 480;

    public byte[] SigningKeyBytes { get; set; } = Array.Empty<byte>();

    public static byte[] ResolveKey(string? configured, string keysPath)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            byte[] bytes;
            try { bytes = Convert.FromBase64String(configured); }
            catch (FormatException) { bytes = System.Text.Encoding.UTF8.GetBytes(configured); }
            if (bytes.Length < 32) throw new InvalidOperationException("Jwt:Key must be at least 32 bytes.");
            return bytes;
        }

        Directory.CreateDirectory(keysPath);
        var file = Path.Combine(keysPath, "jwt-signing.key");
        if (File.Exists(file))
        {
            var existing = Convert.FromBase64String(File.ReadAllText(file).Trim());
            if (existing.Length >= 32) return existing;
        }

        var key = RandomNumberGenerator.GetBytes(64);
        File.WriteAllText(file, Convert.ToBase64String(key));
        try
        {
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch { /* best effort */ }
        return key;
    }
}
