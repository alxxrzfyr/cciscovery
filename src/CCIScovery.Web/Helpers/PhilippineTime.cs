namespace CCIScovery.Web.Helpers;

/// <summary>The Philippines has no daylight saving time, so a fixed UTC+8 offset is exact.</summary>
public static class PhilippineTime
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(8);

    private static readonly DateTime MinLocalDateTime = DateTime.MinValue.Add(Offset);
    private static readonly DateTime MaxUtcDateTime = DateTime.MaxValue.Subtract(Offset);

    public static DateTime ToLocal(DateTime utc)
    {
        var normalized = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        if (normalized >= MaxUtcDateTime)
        {
            return DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Unspecified);
        }

        return DateTime.SpecifyKind(normalized.Add(Offset), DateTimeKind.Unspecified);
    }

    public static bool TryToUtc(DateTime philippineLocal, out DateTime utc)
    {
        var normalized = DateTime.SpecifyKind(philippineLocal, DateTimeKind.Unspecified);
        if (normalized < MinLocalDateTime)
        {
            utc = default;
            return false;
        }

        utc = DateTime.SpecifyKind(normalized.Subtract(Offset), DateTimeKind.Utc);
        return true;
    }
}
