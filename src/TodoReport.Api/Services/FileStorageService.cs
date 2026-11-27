using System.Security.Cryptography;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Options;
using TodoReport.Api.Infrastructure;

namespace TodoReport.Api.Services;

public record StoredFile(string StoredName, string OriginalName, string ContentType, long Size);

/// <summary>
/// Stores uploads outside the web root using random file names. Files are only reachable through
/// authorized download endpoints, are size-limited, and dangerous extensions are rejected.
/// </summary>
public class FileStorageService
{
    private readonly StorageOptions _options;
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();

    private static readonly Dictionary<string, byte[][]> ImageSignatures = new()
    {
        [".png"] = new[] { new byte[] { 0x89, 0x50, 0x4E, 0x47 } },
        [".jpg"] = new[] { new byte[] { 0xFF, 0xD8, 0xFF } },
        [".jpeg"] = new[] { new byte[] { 0xFF, 0xD8, 0xFF } },
        [".gif"] = new[] { "GIF8"u8.ToArray() },
        [".ico"] = new[] { new byte[] { 0x00, 0x00, 0x01, 0x00 } },
        [".webp"] = new[] { "RIFF"u8.ToArray() },
    };

    public FileStorageService(IOptions<StorageOptions> options)
    {
        _options = options.Value;
        Directory.CreateDirectory(_options.UploadsPath);
        Directory.CreateDirectory(_options.BrandingPath);
    }

    public long MaxUploadBytes => _options.MaxUploadBytes;

    public static string SanitizeFileName(string name)
    {
        name = Path.GetFileName(name.Replace('\\', '/'));
        var invalid = Path.GetInvalidFileNameChars().Concat(new[] { '"', '<', '>', '|', ':', '*', '?' }).ToHashSet();
        var clean = new string(name.Where(c => !invalid.Contains(c) && !char.IsControl(c)).ToArray()).Trim().TrimStart('.');
        if (string.IsNullOrWhiteSpace(clean)) clean = "file";
        if (clean.Length > 200)
        {
            var ext = Path.GetExtension(clean);
            clean = clean[..(200 - ext.Length)] + ext;
        }
        return clean;
    }

    public void ValidateAttachment(IFormFile file)
    {
        if (file.Length == 0) throw new AppException($"'{file.FileName}' is empty.");
        if (file.Length > _options.MaxUploadBytes)
            throw new AppException($"'{file.FileName}' exceeds the maximum size of {_options.MaxUploadBytes / 1024 / 1024} MB.");
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (string.IsNullOrEmpty(ext)) throw new AppException($"'{file.FileName}' has no file extension.");
        if (_options.BlockedExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
            throw new AppException($"Files of type '{ext}' are not allowed for security reasons.");
    }

    public async Task<StoredFile> SaveAttachmentAsync(IFormFile file, CancellationToken ct = default)
    {
        ValidateAttachment(file);
        var original = SanitizeFileName(file.FileName);
        var ext = Path.GetExtension(original).ToLowerInvariant();
        var stored = $"{Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant()}{ext}";
        var path = Path.Combine(_options.UploadsPath, stored);
        await using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            await file.CopyToAsync(fs, ct);
        if (!ContentTypes.TryGetContentType(original, out var ctType)) ctType = "application/octet-stream";
        return new StoredFile(stored, original, ctType, file.Length);
    }

    public string? GetAttachmentPath(string storedName) => SafePath(_options.UploadsPath, storedName);

    public void DeleteAttachment(string storedName)
    {
        var p = GetAttachmentPath(storedName);
        if (p != null && File.Exists(p)) File.Delete(p);
    }

    /// <summary>Saves a branding image (logo/favicon). Only raster images with valid signatures are accepted.</summary>
    public async Task<(string StoredName, string ContentType)> SaveBrandingAsync(IFormFile file, string prefix, long maxBytes)
    {
        if (file.Length == 0) throw new AppException("File is empty.");
        if (file.Length > maxBytes) throw new AppException($"Image must be smaller than {maxBytes / 1024} KB.");
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!ImageSignatures.TryGetValue(ext, out var signatures))
            throw new AppException("Only PNG, JPG, GIF, WEBP or ICO images are allowed.");

        await using var ms = new MemoryStream();
        await file.CopyToAsync(ms);
        var bytes = ms.ToArray();
        if (!signatures.Any(sig => bytes.Length >= sig.Length && bytes.AsSpan(0, sig.Length).SequenceEqual(sig)))
            throw new AppException("The file content does not match its image type.");

        var stored = $"{prefix}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant()}{ext}";
        await File.WriteAllBytesAsync(Path.Combine(_options.BrandingPath, stored), bytes);
        ContentTypes.TryGetContentType(stored, out var ctType);
        if (ext == ".ico") ctType = "image/x-icon";
        return (stored, ctType ?? "application/octet-stream");
    }

    public string? GetBrandingPath(string? storedName) => storedName is null ? null : SafePath(_options.BrandingPath, storedName);

    public void DeleteBranding(string? storedName)
    {
        var p = GetBrandingPath(storedName);
        if (p != null && File.Exists(p)) File.Delete(p);
    }

    private static string? SafePath(string root, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Contains('/') || name.Contains('\\') || name.Contains("..")) return null;
        var full = Path.GetFullPath(Path.Combine(root, name));
        return full.StartsWith(Path.GetFullPath(root), StringComparison.Ordinal) ? full : null;
    }
}
