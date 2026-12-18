using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models.Enums;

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
    public void Check_in_stays_open_through_the_last_minute_and_short_post_end_grace_period()
    {
        // Arrange
        var oneMinuteBeforeEnd = EndUtc.AddMinutes(-1);
        var exactEnd = EndUtc;
        var justBeforeGraceEnds = EndUtc + AttendanceWindow.PostEndGracePeriod - TimeSpan.FromSeconds(1);
        var graceEnded = EndUtc + AttendanceWindow.PostEndGracePeriod;

        // Act & Assert
        Assert.That(AttendanceWindow.PostEndGracePeriod, Is.GreaterThanOrEqualTo(TimeSpan.FromMinutes(1)));
        Assert.That(AttendanceWindow.IsOpen(StartUtc, EndUtc, oneMinuteBeforeEnd), Is.True);
        Assert.That(AttendanceWindow.IsClosed(EndUtc, oneMinuteBeforeEnd), Is.False);
        Assert.That(AttendanceWindow.IsOpen(StartUtc, EndUtc, exactEnd), Is.True);
        Assert.That(AttendanceWindow.IsClosed(EndUtc, exactEnd), Is.False);
        Assert.That(AttendanceWindow.IsOpen(StartUtc, EndUtc, justBeforeGraceEnds), Is.True);
        Assert.That(AttendanceWindow.IsClosed(EndUtc, justBeforeGraceEnds), Is.False);
        Assert.That(AttendanceWindow.IsClosed(EndUtc, graceEnded), Is.True);
        Assert.That(AttendanceWindow.IsOpen(StartUtc, EndUtc, graceEnded), Is.False);
    }

    [Test]
    public void Opens_at_utc_clamps_safely_at_date_time_min_value()
    {
        // Arrange & Act
        var opens = AttendanceWindow.OpensAtUtc(DateTime.MinValue);

        // Assert
        Assert.That(opens, Is.EqualTo(DateTime.MinValue));
    }

    [TestCase(EventType.OnSite, true)]
    [TestCase(EventType.Hybrid, true)]
    [TestCase(EventType.Online, false)]
    public void Check_in_support_is_limited_to_events_with_an_on_site_component(EventType eventType, bool expected)
    {
        Assert.That(AttendanceWindow.SupportsCheckIn(eventType), Is.EqualTo(expected));
    }

    [Test]
    public void Token_generator_omits_ambiguous_characters_and_always_produces_six_characters()
    {
        var alphabet = CheckInTokenGenerator.Alphabet;
        foreach (var ambiguous in new[] { '0', 'O', '1', 'I', 'L' })
        {
            Assert.That(alphabet, Does.Not.Contain(ambiguous));
        }

        for (var i = 0; i < 50; i++)
        {
            Assert.That(CheckInTokenGenerator.Generate(), Does.Match("^[A-HJKM-NP-Z2-9]{6}$"));
        }
    }
}
