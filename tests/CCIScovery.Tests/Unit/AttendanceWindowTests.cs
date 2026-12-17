using CCIScovery.Web.Helpers;

namespace CCIScovery.Tests.Unit;

[TestFixture]
public sealed class AttendanceWindowTests
{
    private static readonly DateTime StartUtc = new(2027, 1, 15, 6, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime EndUtc = new(2027, 1, 15, 9, 0, 0, DateTimeKind.Utc);

    [Test]
    public void Check_in_is_not_open_three_hours_or_two_hours_and_one_second_before_start()
    {
        // Arrange
        var threeHoursBefore = StartUtc.AddHours(-3);
        var justBeforeWindow = StartUtc.AddHours(-2).AddSeconds(-1);

        // Act & Assert
        Assert.That(AttendanceWindow.IsNotYetOpen(StartUtc, threeHoursBefore), Is.True);
        Assert.That(AttendanceWindow.IsOpen(StartUtc, EndUtc, threeHoursBefore), Is.False);
        Assert.That(AttendanceWindow.IsNotYetOpen(StartUtc, justBeforeWindow), Is.True);
        Assert.That(AttendanceWindow.IsOpen(StartUtc, EndUtc, justBeforeWindow), Is.False);
    }

    [Test]
    public void Check_in_opens_exactly_two_hours_before_start_and_stays_open_during_event()
    {
        // Arrange
        var exactOpen = StartUtc.AddHours(-2);
        var duringEvent = StartUtc.AddMinutes(30);

        // Act & Assert
        Assert.That(AttendanceWindow.IsNotYetOpen(StartUtc, exactOpen), Is.False);
        Assert.That(AttendanceWindow.IsOpen(StartUtc, EndUtc, exactOpen), Is.True);
        Assert.That(AttendanceWindow.IsOpen(StartUtc, EndUtc, duringEvent), Is.True);
        Assert.That(AttendanceWindow.IsClosed(EndUtc, duringEvent), Is.False);
    }

    [Test]
    public void Check_in_closes_at_exact_end_time_and_after_end()
    {
        // Arrange
        var exactEnd = EndUtc;
        var afterEnd = EndUtc.AddSeconds(1);

        // Act & Assert
        Assert.That(AttendanceWindow.IsClosed(EndUtc, exactEnd), Is.True);
        Assert.That(AttendanceWindow.IsOpen(StartUtc, EndUtc, exactEnd), Is.False);
        Assert.That(AttendanceWindow.IsClosed(EndUtc, afterEnd), Is.True);
        Assert.That(AttendanceWindow.IsOpen(StartUtc, EndUtc, afterEnd), Is.False);
    }

    [Test]
    public void Opens_at_utc_clamps_safely_at_date_time_min_value()
    {
        // Arrange & Act
        var opens = AttendanceWindow.OpensAtUtc(DateTime.MinValue);

        // Assert
        Assert.That(opens, Is.EqualTo(DateTime.MinValue));
    }
}
