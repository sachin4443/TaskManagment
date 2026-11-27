using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using TodoReport.Api.Data;
using TodoReport.Api.Domain;
using TodoReport.Api.Infrastructure;

namespace TodoReport.Api.Services;

/// <summary>Single-use, hashed, expiring password reset tokens.</summary>
public class PasswordResetService
{
    private readonly AppDbContext _db;
    private readonly PasswordService _passwords;

    public PasswordResetService(AppDbContext db, PasswordService passwords)
    {
        _db = db;
        _passwords = passwords;
    }

    public static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    public async Task<string> CreateTokenAsync(User user, TimeSpan lifetime)
    {
        // Invalidate earlier outstanding tokens.
        var old = await _db.PasswordResetTokens.Where(t => t.UserId == user.Id && t.UsedAt == null).ToListAsync();
        foreach (var t in old) t.UsedAt = DateTime.UtcNow;

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');
        _db.PasswordResetTokens.Add(new PasswordResetToken
        {
            UserId = user.Id,
            TokenHash = HashToken(token),
            ExpiresAt = DateTime.UtcNow.Add(lifetime)
        });
        await _db.SaveChangesAsync();
        return token;
    }

    public async Task<User> ResetAsync(string token, string newPassword)
    {
        PasswordService.EnsureValid(newPassword);
        var hash = HashToken(token ?? "");
        var record = await _db.PasswordResetTokens.Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == hash);
        if (record is null || record.UsedAt != null || record.ExpiresAt < DateTime.UtcNow)
            throw new AppException("This reset link is invalid or has expired.");

        var user = record.User;
        if (user.Status is UserStatus.Rejected or UserStatus.Inactive)
            throw new AppException("This account is not active.");

        user.PasswordHash = _passwords.Hash(user, newPassword);
        user.SecurityStamp = Guid.NewGuid().ToString("N");
        user.FailedLoginCount = 0;
        user.LockoutEndUtc = null;
        user.UpdatedAt = DateTime.UtcNow;
        record.UsedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return user;
    }
}
