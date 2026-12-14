using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models.Enums;

namespace CCIScovery.Tests.Unit;

public sealed class LiveUpdateTrackerTests
{
    [Fact]
    public void Notify_methods_increment_only_their_intended_scopes()
    {
        var tracker = new LiveUpdateTracker();

        var anon0 = tracker.GetScopeVersion(string.Empty, null);
        var student0 = tracker.GetScopeVersion(AppRoles.Student, 10);
        var otherStudent0 = tracker.GetScopeVersion(AppRoles.Student, 20);
        var org0 = tracker.GetScopeVersion(AppRoles.Organization, 30);
        var admin0 = tracker.GetScopeVersion(AppRoles.Administrator, 40);

        tracker.NotifyAdminChanged();
        Assert.Equal(anon0, tracker.GetScopeVersion(string.Empty, null));
        Assert.Equal(student0, tracker.GetScopeVersion(AppRoles.Student, 10));
        Assert.Equal(org0, tracker.GetScopeVersion(AppRoles.Organization, 30));
        Assert.Equal(admin0 + 1, tracker.GetScopeVersion(AppRoles.Administrator, 40));

        tracker.NotifyOrganizationsChanged();
        Assert.Equal(anon0, tracker.GetScopeVersion(string.Empty, null));
        Assert.Equal(student0, tracker.GetScopeVersion(AppRoles.Student, 10));
        Assert.Equal(org0 + 1, tracker.GetScopeVersion(AppRoles.Organization, 30));

        tracker.NotifyEventsChanged();
        Assert.Equal(anon0 + 1, tracker.GetScopeVersion(string.Empty, null));
        Assert.Equal(student0 + 1, tracker.GetScopeVersion(AppRoles.Student, 10));
        Assert.Equal(org0 + 1, tracker.GetScopeVersion(AppRoles.Organization, 30));

        tracker.NotifyUserChanged(10);
        Assert.Equal(student0 + 2, tracker.GetScopeVersion(AppRoles.Student, 10));
        Assert.Equal(otherStudent0 + 1, tracker.GetScopeVersion(AppRoles.Student, 20));

        tracker.NotifyAllWorkspacesChanged();
        Assert.Equal(anon0 + 2, tracker.GetScopeVersion(string.Empty, null));
        Assert.Equal(student0 + 3, tracker.GetScopeVersion(AppRoles.Student, 10));
        Assert.Equal(org0 + 2, tracker.GetScopeVersion(AppRoles.Organization, 30));
        Assert.Equal(admin0 + 2, tracker.GetScopeVersion(AppRoles.Administrator, 40));
    }

    [Fact]
    public async Task WaitForChangeAsync_returns_immediately_when_observed_version_is_stale()
    {
        var tracker = new LiveUpdateTracker();
        var current = tracker.GetScopeVersion(AppRoles.Student, 1);

        tracker.NotifyEventsChanged();

        var changed = await tracker.WaitForChangeAsync(
            current,
            AppRoles.Student,
            1,
            TimeSpan.FromSeconds(5),
            CancellationToken.None
        );

        Assert.True(changed);
    }

    [Fact]
    public async Task WaitForChangeAsync_ignores_unrelated_pulses_and_wakes_on_matching_scope()
    {
        var tracker = new LiveUpdateTracker();
        var studentVersion = tracker.GetScopeVersion(AppRoles.Student, 7);

        var waitTask = tracker.WaitForChangeAsync(
            studentVersion,
            AppRoles.Student,
            7,
            TimeSpan.FromMilliseconds(250),
            CancellationToken.None
        );

        // Unrelated admin pulse must not resolve WaitForChangeAsync as changed.
        tracker.NotifyAdminChanged();
        Assert.False(await waitTask);

        // Matching user pulse wakes immediately with true.
        var waitMatchTask = tracker.WaitForChangeAsync(
            studentVersion,
            AppRoles.Student,
            7,
            TimeSpan.FromSeconds(5),
            CancellationToken.None
        );
        tracker.NotifyUserChanged(7);
        Assert.True(await waitMatchTask);
    }

    [Fact]
    public async Task WaitForChangeAsync_honors_cancellation()
    {
        var tracker = new LiveUpdateTracker();
        var version = tracker.GetScopeVersion(AppRoles.Administrator, 1);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            tracker.WaitForChangeAsync(version, AppRoles.Administrator, 1, TimeSpan.FromSeconds(5), cts.Token)
        );
    }
}
