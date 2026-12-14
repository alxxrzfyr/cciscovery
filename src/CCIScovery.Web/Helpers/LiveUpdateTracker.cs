using System.Collections.Concurrent;
using System.Diagnostics;
using CCIScovery.Web.Models.Enums;

namespace CCIScovery.Web.Helpers;

/// <summary>
/// Tracks live state versions across Student/Public, Organization, Administrator, and per-user scopes
/// and wakes waiting Server-Sent Events streams immediately when mutations occur.
/// </summary>
public sealed class LiveUpdateTracker
{
    private const int MaxTrackedUsers = 10_000;

    private readonly Lock _signalLock = new();
    private TaskCompletionSource _signal = CreateSignal();

    private long _eventsVersion = 1;
    private long _organizationsVersion = 1;
    private long _adminVersion = 1;
    private readonly ConcurrentDictionary<int, long> _userVersions = new();

    public void NotifyEventsChanged()
    {
        Interlocked.Increment(ref _eventsVersion);
        Pulse();
    }

    public void NotifyOrganizationsChanged()
    {
        Interlocked.Increment(ref _organizationsVersion);
        Pulse();
    }

    public void NotifyAdminChanged()
    {
        Interlocked.Increment(ref _adminVersion);
        Pulse();
    }

    public void NotifyUserChanged(int userId)
    {
        if (_userVersions.Count >= MaxTrackedUsers)
        {
            _userVersions.Clear();
        }

        _userVersions.AddOrUpdate(userId, 1, static (_, current) => current + 1);
        Pulse();
    }

    public void NotifyAllWorkspacesChanged()
    {
        Interlocked.Increment(ref _eventsVersion);
        Interlocked.Increment(ref _organizationsVersion);
        Interlocked.Increment(ref _adminVersion);
        Pulse();
    }

    public long GetScopeVersion(string? role, int? userId)
    {
        var baseVersion = role switch
        {
            AppRoles.Administrator => Interlocked.Read(ref _adminVersion),
            AppRoles.Organization => Interlocked.Read(ref _organizationsVersion),
            _ => Interlocked.Read(ref _eventsVersion),
        };

        var userVersion = userId is { } id && _userVersions.TryGetValue(id, out var existing) ? existing : 0;

        return baseVersion + userVersion;
    }

    public async Task<bool> WaitForChangeAsync(
        long observedVersion,
        string? role,
        int? userId,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        var started = Stopwatch.GetTimestamp();

        while (true)
        {
            Task waitTask;
            lock (_signalLock)
            {
                if (GetScopeVersion(role, userId) != observedVersion)
                {
                    return true;
                }

                waitTask = _signal.Task;
            }

            var remaining = timeout - Stopwatch.GetElapsedTime(started);
            if (remaining <= TimeSpan.Zero)
            {
                return false;
            }

            try
            {
                await waitTask.WaitAsync(remaining, cancellationToken);
                if (GetScopeVersion(role, userId) != observedVersion)
                {
                    return true;
                }
            }
            catch (TimeoutException)
            {
                return false;
            }
        }
    }

    private void Pulse()
    {
        TaskCompletionSource previous;
        lock (_signalLock)
        {
            previous = _signal;
            _signal = CreateSignal();
        }

        previous.TrySetResult();
    }

    private static TaskCompletionSource CreateSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
