using CCIScovery.Web.Helpers;

namespace CCIScovery.Tests.Unit;

public sealed class PhilippineTimeTests
{
    [Fact]
    public void ToLocal_converts_normal_utc_timestamp_to_philippine_time()
    {
        var utc = new DateTime(2026, 12, 14, 10, 30, 0, DateTimeKind.Utc);

        var local = PhilippineTime.ToLocal(utc);

        Assert.Equal(new DateTime(2026, 12, 14, 18, 30, 0, DateTimeKind.Unspecified), local);
        Assert.Equal(DateTimeKind.Unspecified, local.Kind);
    }

    [Fact]
    public void ToLocal_clamps_timestamps_near_max_value_without_throwing()
    {
        var nearMax = DateTime.SpecifyKind(DateTime.MaxValue.AddHours(-1), DateTimeKind.Utc);
        var exactBoundary = DateTime.SpecifyKind(DateTime.MaxValue.AddHours(-8), DateTimeKind.Utc);
        var max = DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc);

        foreach (var utc in new[] { nearMax, exactBoundary, max })
        {
            var local = PhilippineTime.ToLocal(utc);
            Assert.Equal(DateTime.MaxValue, local);
            Assert.Equal(DateTimeKind.Unspecified, local.Kind);
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(7, 59)]
    public void TryToUtc_returns_false_before_minimum_convertible_philippine_time(int hour, int minute)
    {
        var local = new DateTime(1, 1, 1, hour, minute, 0, DateTimeKind.Unspecified);

        var converted = PhilippineTime.TryToUtc(local, out var utc);

        Assert.False(converted);
        Assert.Equal(default, utc);
    }

    [Fact]
    public void TryToUtc_converts_minimum_boundary_and_normal_dates_to_exact_utc()
    {
        var boundaryLocal = new DateTime(1, 1, 1, 8, 0, 0, DateTimeKind.Unspecified);
        var boundaryConverted = PhilippineTime.TryToUtc(boundaryLocal, out var boundaryUtc);

        Assert.True(boundaryConverted);
        Assert.Equal(new DateTime(1, 1, 1, 0, 0, 0, DateTimeKind.Utc), boundaryUtc);
        Assert.Equal(DateTimeKind.Utc, boundaryUtc.Kind);

        var normalLocal = new DateTime(2026, 12, 14, 18, 30, 0, DateTimeKind.Unspecified);
        var normalConverted = PhilippineTime.TryToUtc(normalLocal, out var normalUtc);

        Assert.True(normalConverted);
        Assert.Equal(new DateTime(2026, 12, 14, 10, 30, 0, DateTimeKind.Utc), normalUtc);
        Assert.Equal(DateTimeKind.Utc, normalUtc.Kind);
    }

    [Fact]
    public void ToLocal_and_TryToUtc_preserve_year_rollover_and_min_max_boundaries()
    {
        var rolloverUtc = new DateTime(2026, 12, 31, 18, 0, 0, DateTimeKind.Utc);
        Assert.Equal(new DateTime(2027, 1, 1, 2, 0, 0, DateTimeKind.Unspecified), PhilippineTime.ToLocal(rolloverUtc));

        Assert.Equal(
            new DateTime(1, 1, 1, 8, 0, 0, DateTimeKind.Unspecified),
            PhilippineTime.ToLocal(DateTime.MinValue)
        );

        var justBelowBoundary = DateTime.SpecifyKind(DateTime.MaxValue.AddHours(-8).AddTicks(-1), DateTimeKind.Utc);
        Assert.Equal(
            DateTime.SpecifyKind(justBelowBoundary.AddHours(8), DateTimeKind.Unspecified),
            PhilippineTime.ToLocal(justBelowBoundary)
        );

        Assert.False(PhilippineTime.TryToUtc(new DateTime(1, 1, 1, 7, 59, 59).AddTicks(9_999_999), out _));
        Assert.True(PhilippineTime.TryToUtc(DateTime.MaxValue, out var maxUtc));
        Assert.Equal(DateTimeKind.Utc, maxUtc.Kind);
    }
}
