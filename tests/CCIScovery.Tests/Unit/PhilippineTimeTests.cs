using CCIScovery.Web.Helpers;

namespace CCIScovery.Tests.Unit;

[TestFixture]
public sealed class PhilippineTimeTests
{
    [Test]
    public void ToLocal_converts_normal_utc_timestamp_to_philippine_time()
    {
        // Arrange
        var utc = new DateTime(2026, 12, 14, 10, 30, 0, DateTimeKind.Utc);

        // Act
        var local = PhilippineTime.ToLocal(utc);

        // Assert
        Assert.That(local, Is.EqualTo(new DateTime(2026, 12, 14, 18, 30, 0, DateTimeKind.Unspecified)));
        Assert.That(local.Kind, Is.EqualTo(DateTimeKind.Unspecified));
    }

    [Test]
    public void ToLocal_clamps_timestamps_near_max_value_without_throwing()
    {
        // Arrange
        var nearMax = DateTime.SpecifyKind(DateTime.MaxValue.AddHours(-1), DateTimeKind.Utc);
        var exactBoundary = DateTime.SpecifyKind(DateTime.MaxValue.AddHours(-8), DateTimeKind.Utc);
        var max = DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc);

        foreach (var utc in new[] { nearMax, exactBoundary, max })
        {
            // Act
            var local = PhilippineTime.ToLocal(utc);

            // Assert
            Assert.That(local, Is.EqualTo(DateTime.MaxValue));
            Assert.That(local.Kind, Is.EqualTo(DateTimeKind.Unspecified));
        }
    }

    [TestCase(0, 0)]
    [TestCase(7, 59)]
    public void TryToUtc_returns_false_before_minimum_convertible_philippine_time(int hour, int minute)
    {
        // Arrange
        var local = new DateTime(1, 1, 1, hour, minute, 0, DateTimeKind.Unspecified);

        // Act
        var converted = PhilippineTime.TryToUtc(local, out var utc);

        // Assert
        Assert.That(converted, Is.False);
        Assert.That(utc, Is.EqualTo(default(DateTime)));
    }

    [Test]
    public void TryToUtc_converts_minimum_boundary_and_normal_dates_to_exact_utc()
    {
        // Arrange
        var boundaryLocal = new DateTime(1, 1, 1, 8, 0, 0, DateTimeKind.Unspecified);
        var normalLocal = new DateTime(2026, 12, 14, 18, 30, 0, DateTimeKind.Unspecified);

        // Act
        var boundaryConverted = PhilippineTime.TryToUtc(boundaryLocal, out var boundaryUtc);
        var normalConverted = PhilippineTime.TryToUtc(normalLocal, out var normalUtc);

        // Assert
        Assert.That(boundaryConverted, Is.True);
        Assert.That(boundaryUtc, Is.EqualTo(new DateTime(1, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
        Assert.That(boundaryUtc.Kind, Is.EqualTo(DateTimeKind.Utc));

        Assert.That(normalConverted, Is.True);
        Assert.That(normalUtc, Is.EqualTo(new DateTime(2026, 12, 14, 10, 30, 0, DateTimeKind.Utc)));
        Assert.That(normalUtc.Kind, Is.EqualTo(DateTimeKind.Utc));
    }

    [Test]
    public void ToLocal_and_TryToUtc_preserve_year_rollover_and_min_max_boundaries()
    {
        // Arrange
        var rolloverUtc = new DateTime(2026, 12, 31, 18, 0, 0, DateTimeKind.Utc);
        var justBelowBoundary = DateTime.SpecifyKind(DateTime.MaxValue.AddHours(-8).AddTicks(-1), DateTimeKind.Utc);

        // Act
        var rolloverLocal = PhilippineTime.ToLocal(rolloverUtc);
        var minLocal = PhilippineTime.ToLocal(DateTime.MinValue);
        var justBelowLocal = PhilippineTime.ToLocal(justBelowBoundary);
        var belowMinConverted = PhilippineTime.TryToUtc(new DateTime(1, 1, 1, 7, 59, 59).AddTicks(9_999_999), out _);
        var maxConverted = PhilippineTime.TryToUtc(DateTime.MaxValue, out var maxUtc);

        // Assert
        Assert.That(rolloverLocal, Is.EqualTo(new DateTime(2027, 1, 1, 2, 0, 0, DateTimeKind.Unspecified)));
        Assert.That(minLocal, Is.EqualTo(new DateTime(1, 1, 1, 8, 0, 0, DateTimeKind.Unspecified)));
        Assert.That(
            justBelowLocal,
            Is.EqualTo(DateTime.SpecifyKind(justBelowBoundary.AddHours(8), DateTimeKind.Unspecified))
        );
        Assert.That(belowMinConverted, Is.False);
        Assert.That(maxConverted, Is.True);
        Assert.That(maxUtc.Kind, Is.EqualTo(DateTimeKind.Utc));
    }
}
