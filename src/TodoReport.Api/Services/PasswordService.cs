using Microsoft.AspNetCore.Identity;
using TodoReport.Api.Domain;
using TodoReport.Api.Infrastructure;

namespace TodoReport.Api.Services;

/// <summary>PBKDF2 password hashing (ASP.NET Core Identity hasher) and password policy enforcement.</summary>
public class PasswordService
{
    private readonly PasswordHasher<User> _hasher = new();

    public const int MinLength = 8;
    private static readonly Lazy<string> DummyHash = new(() => new PasswordHasher<User>().HashPassword(new User(), Guid.NewGuid().ToString()));

    /// <summary>Performs a hash verification against a throwaway hash (equalizes timing for unknown users).</summary>
    public void VerifyDummy(string password) =>
        _hasher.VerifyHashedPassword(new User(), DummyHash.Value, password ?? "");

    public string Hash(User user, string password) => _hasher.HashPassword(user, password);

    public bool Verify(User user, string password, out bool needsRehash)
    {
        needsRehash = false;
        if (string.IsNullOrEmpty(user.PasswordHash)) return false;
        var result = _hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        needsRehash = result == PasswordVerificationResult.SuccessRehashNeeded;
        return result != PasswordVerificationResult.Failed;
    }

    public static IReadOnlyList<string> Validate(string? password)
    {
        var errors = new List<string>();
        if (string.IsNullOrEmpty(password) || password.Length < MinLength)
            errors.Add($"Password must be at least {MinLength} characters.");
        if (password != null)
        {
            if (!password.Any(char.IsUpper)) errors.Add("Password must contain an uppercase letter.");
            if (!password.Any(char.IsLower)) errors.Add("Password must contain a lowercase letter.");
            if (!password.Any(char.IsDigit)) errors.Add("Password must contain a digit.");
            if (password.Length > 128) errors.Add("Password must be at most 128 characters.");
        }
        return errors;
    }

    public static void EnsureValid(string? password)
    {
        var errors = Validate(password);
        if (errors.Count > 0) throw new AppException(string.Join(" ", errors));
    }

    /// <summary>Random password satisfying the policy (used for imported/created users before they set their own).</summary>
    public static string GenerateRandom()
    {
        const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ", lower = "abcdefghijkmnopqrstuvwxyz", digits = "23456789", symbols = "!@#$%*?";
        var all = upper + lower + digits + symbols;
        var chars = new List<char>
        {
            upper[System.Security.Cryptography.RandomNumberGenerator.GetInt32(upper.Length)],
            lower[System.Security.Cryptography.RandomNumberGenerator.GetInt32(lower.Length)],
            digits[System.Security.Cryptography.RandomNumberGenerator.GetInt32(digits.Length)],
            symbols[System.Security.Cryptography.RandomNumberGenerator.GetInt32(symbols.Length)],
        };
        while (chars.Count < 16) chars.Add(all[System.Security.Cryptography.RandomNumberGenerator.GetInt32(all.Length)]);
        return new string(chars.OrderBy(_ => System.Security.Cryptography.RandomNumberGenerator.GetInt32(1000)).ToArray());
    }
}
