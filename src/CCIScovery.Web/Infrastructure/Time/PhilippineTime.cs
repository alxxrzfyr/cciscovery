namespace CCIScovery.Web.Infrastructure.Time;

/// <summary>The Philippines has no daylight saving time, so a fixed UTC+8 offset is exact.</summary>
public static class PhilippineTime
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(8);

    public static DateTime ToLocal(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).Add(Offset);
}
