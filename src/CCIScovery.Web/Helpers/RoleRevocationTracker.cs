using Microsoft.Extensions.Caching.Memory;

namespace CCIScovery.Web.Helpers;

/// <summary>
/// Tracks recently demoted or role-changed users so their existing auth cookie triggers an immediate
/// security-stamp revalidation on their very next request rather than waiting for the validation interval.
/// </summary>
public sealed class RoleRevocationTracker(IMemoryCache cache)
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(2);

    public void MarkRevoked(int userId, string? validSecurityStamp = null) =>
        cache.Set(Key(userId), new RevocationEntry(validSecurityStamp), Window);

    public bool IsRevoked(int userId) => cache.TryGetValue(Key(userId), out _);

    public bool IsStampRevoked(int userId, string? cookieSecurityStamp) =>
        cache.TryGetValue(Key(userId), out RevocationEntry? entry)
        && (
            string.IsNullOrEmpty(entry?.ValidSecurityStamp)
            || !string.Equals(cookieSecurityStamp, entry.ValidSecurityStamp, StringComparison.Ordinal)
        );

    private static string Key(int userId) => $"role-revoked:{userId}";

    private sealed record RevocationEntry(string? ValidSecurityStamp);
}
