using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models.Enums;

namespace CCIScovery.Tests.Unit;

[TestFixture]
public sealed class LiveUpdateTrackerTests
{
    [Test]
    public void Notify_methods_increment_only_their_intended_scopes()
    {
        // Arrange
        var tracker = new LiveUpdateTracker();
        var anon0 = tracker.GetScopeVersion(string.Empty, null);
        var student0 = tracker.GetScopeVersion(AppRoles.Student, 10);
        var otherStudent0 = tracker.GetScopeVersion(AppRoles.Student, 20);
        var org0 = tracker.GetScopeVersion(AppRoles.Organization, 30);
        var admin0 = tracker.GetScopeVersion(AppRoles.Administrator, 40);

        // Act & Assert
        tracker.NotifyAdminChanged();
        Assert.That(tracker.GetScopeVersion(string.Empty, null), Is.EqualTo(anon0));
        Assert.That(tracker.GetScopeVersion(AppRoles.Student, 10), Is.EqualTo(student0));
        Assert.That(tracker.GetScopeVersion(AppRoles.Organization, 30), Is.EqualTo(org0));
        Assert.That(tracker.GetScopeVersion(AppRoles.Administrator, 40), Is.EqualTo(admin0 + 1));

        tracker.NotifyOrganizationsChanged();
        Assert.That(tracker.GetScopeVersion(string.Empty, null), Is.EqualTo(anon0));
        Assert.That(tracker.GetScopeVersion(AppRoles.Student, 10), Is.EqualTo(student0));
        Assert.That(tracker.GetScopeVersion(AppRoles.Organization, 30), Is.EqualTo(org0 + 1));

        tracker.NotifyEventsChanged();
        Assert.That(tracker.GetScopeVersion(string.Empty, null), Is.EqualTo(anon0 + 1));
        Assert.That(tracker.GetScopeVersion(AppRoles.Student, 10), Is.EqualTo(student0 + 1));
        Assert.That(tracker.GetScopeVersion(AppRoles.Organization, 30), Is.EqualTo(org0 + 1));

        tracker.NotifyUserChanged(10);
        Assert.That(tracker.GetScopeVersion(AppRoles.Student, 10), Is.EqualTo(student0 + 2));
        Assert.That(tracker.GetScopeVersion(AppRoles.Student, 20), Is.EqualTo(otherStudent0 + 1));

        tracker.NotifyAllWorkspacesChanged();
        Assert.That(tracker.GetScopeVersion(string.Empty, null), Is.EqualTo(anon0 + 2));
        Assert.That(tracker.GetScopeVersion(AppRoles.Student, 10), Is.EqualTo(student0 + 3));
        Assert.That(tracker.GetScopeVersion(AppRoles.Organization, 30), Is.EqualTo(org0 + 2));
        Assert.That(tracker.GetScopeVersion(AppRoles.Administrator, 40), Is.EqualTo(admin0 + 2));
    }

    [Test]
    public async Task WaitForChangeAsync_returns_immediately_when_observed_version_is_stale()
    {
        // Arrange
        var tracker = new LiveUpdateTracker();
        var current = tracker.GetScopeVersion(AppRoles.Student, 1);

        // Act
        tracker.NotifyEventsChanged();
        var changed = await tracker.WaitForChangeAsync(
            current,
            AppRoles.Student,
            1,
            TimeSpan.FromSeconds(5),
            CancellationToken.None
        );

        // Assert
        Assert.That(changed, Is.True);
    }

    [Test]
    public async Task WaitForChangeAsync_ignores_unrelated_pulses_and_wakes_on_matching_scope()
    {
        // Arrange
        var tracker = new LiveUpdateTracker();
        var studentVersion = tracker.GetScopeVersion(AppRoles.Student, 7);

        // Act
        var waitTask = tracker.WaitForChangeAsync(
            studentVersion,
            AppRoles.Student,
            7,
            TimeSpan.FromMilliseconds(250),
            CancellationToken.None
        );

        // Unrelated admin pulse must not resolve WaitForChangeAsync as changed.
        tracker.NotifyAdminChanged();

        // Assert
        Assert.That(await waitTask, Is.False);

        // Arrange & Act: Matching user pulse wakes immediately with true.
        var waitMatchTask = tracker.WaitForChangeAsync(
            studentVersion,
            AppRoles.Student,
            7,
            TimeSpan.FromSeconds(5),
            CancellationToken.None
        );
        tracker.NotifyUserChanged(7);

        // Assert
        Assert.That(await waitMatchTask, Is.True);
    }

    [Test]
    public void WaitForChangeAsync_honors_cancellation()
    {
        // Arrange
        var tracker = new LiveUpdateTracker();
        var version = tracker.GetScopeVersion(AppRoles.Administrator, 1);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act & Assert
        Assert.CatchAsync<OperationCanceledException>(() =>
            tracker.WaitForChangeAsync(version, AppRoles.Administrator, 1, TimeSpan.FromSeconds(5), cts.Token)
        );
    }
}
