using System.Security.Cryptography;
using System.Text;
using CCIScovery.Web.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Memory;

namespace CCIScovery.Web.Helpers;

/// <summary>
/// Equalizes login timing and tracks failed login attempts for non-existent emails in memory
/// so locked-out real accounts and unknown emails produce identical timing and error behavior.
/// </summary>
public sealed class UnknownAccountLockoutTracker : IDisposable
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan LockoutWindow = TimeSpan.FromMinutes(5);
    private static readonly ApplicationUser DummyUser = new() { UserName = "dummy@cciscovery.local" };
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = 4096 });
    private readonly PasswordHasher<ApplicationUser> _passwordHasher = new();
    private readonly string _dummyHash = new PasswordHasher<ApplicationUser>().HashPassword(
        DummyUser,
        "Dummy@Passw0rd!99"
    );

    public void EqualizeAndRecordFailure(string normalizedEmail, string suppliedPassword)
    {
        normalizedEmail = normalizedEmail.Trim().ToUpperInvariant();
        var key = Key(normalizedEmail);
        var state = _cache.GetOrCreate(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = LockoutWindow;
            entry.Size = 1;
            return new AttemptState();
        })!;

        lock (state)
        {
            if (state.Count >= MaxAttempts)
            {
                return;
            }

            state.Count++;
        }

        _ = _passwordHasher.VerifyHashedPassword(DummyUser, _dummyHash, suppliedPassword);
    }

    public void Dispose() => _cache.Dispose();

    private static string Key(string normalizedEmail)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalizedEmail));
        return $"unknown-login:{Convert.ToHexString(hash)}";
    }

    private sealed class AttemptState
    {
        public int Count { get; set; }
    }
}
