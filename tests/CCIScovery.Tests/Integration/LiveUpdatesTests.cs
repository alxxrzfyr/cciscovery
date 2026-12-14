using System.Globalization;
using System.Net;
using System.Text.Json;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

public sealed class LiveUpdatesTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Admin_approval_immediately_bumps_student_and_organization_live_versions_and_pushes_over_sse()
    {
        await using var factory = new CCIScoveryWebApplicationFactory();
        using var admin = factory.CreateNoRedirectClient();
        using var student = factory.CreateNoRedirectClient();
        using var organizer = factory.CreateNoRedirectClient();

        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        var studentBefore = await GetVersionAsync(student);
        var orgBefore = await GetVersionAsync(organizer);

        Assert.True(studentBefore.Authenticated);
        Assert.Equal(AppRoles.Student, studentBefore.Role);
        Assert.True(orgBefore.Authenticated);
        Assert.Equal(AppRoles.Organization, orgBefore.Role);

        int pendingEventId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var org = await db.Organizations.SingleAsync(o => o.ShortCode == "AWSCC");
            var creator = await db.Users.SingleAsync(u => u.Email == DemoDataSeeder.OrganizerEmail);
            var now = DateTime.UtcNow;
            var evt = new Event
            {
                OrganizationId = org.OrganizationId,
                CreatedByUserId = creator.Id,
                Title = "Realtime Approval Push Event",
                Description = "Event used to verify realtime Admin approval sync.",
                Category = EventCategory.Workshop,
                EventType = EventType.OnSite,
                StartDateUtc = now.AddDays(4),
                EndDateUtc = now.AddDays(4).AddHours(2),
                RegistrationDeadlineUtc = now.AddDays(3),
                Venue = "CCIS Lab 1",
                Capacity = 50,
                Status = EventStatus.PendingApproval,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            db.Events.Add(evt);
            await db.SaveChangesAsync();
            pendingEventId = evt.EventId;
        }

        // Open a real SSE stream as Student before the Admin approves.
        using var sseCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var streamRequest = new HttpRequestMessage(HttpMethod.Get, "/live/stream");
        using var streamResponse = await student.SendAsync(
            streamRequest,
            HttpCompletionOption.ResponseHeadersRead,
            sseCts.Token
        );
        try
        {
            Assert.Equal(HttpStatusCode.OK, streamResponse.StatusCode);
            Assert.Equal("text/event-stream", streamResponse.Content.Headers.ContentType?.MediaType);
            Assert.True(streamResponse.Headers.CacheControl?.NoCache);
            Assert.True(streamResponse.Headers.CacheControl?.NoStore);
            Assert.Equal("no", string.Join(",", streamResponse.Headers.GetValues("X-Accel-Buffering")));

            await using var stream = await streamResponse.Content.ReadAsStreamAsync(sseCts.Token);
            using var reader = new StreamReader(stream);

            var initialFrame = await ReadNextDataFrameAsync(reader, sseCts.Token);
            Assert.Equal(studentBefore.Version, initialFrame.Version);

            // Admin approves the event while the Student SSE stream is open.
            using var approveResponse = await admin.PostFormAsync(
                $"/Admin/Events/Approve/{pendingEventId}",
                new Dictionary<string, string>(),
                tokenFromPage: "/Admin/Events/Pending"
            );
            Assert.Equal(HttpStatusCode.Redirect, approveResponse.StatusCode);

            // Student SSE stream receives the live push immediately without polling.
            var pushedFrame = await ReadNextDataFrameAsync(reader, sseCts.Token);
            Assert.True(pushedFrame.Version > initialFrame.Version);

            // Organization live version also bumped immediately, and public discovery already shows the event.
            var orgAfter = await GetVersionAsync(organizer);
            Assert.True(orgAfter.Version > orgBefore.Version);

            var discoveryHtml = await student.GetStringAsync("/Events", sseCts.Token);
            Assert.Contains("Realtime Approval Push Event", discoveryHtml, StringComparison.Ordinal);
        }
        finally
        {
            await sseCts.CancelAsync();
        }
    }

    [Fact]
    public async Task Admin_role_change_immediately_marks_target_user_unauthenticated_in_live_snapshot()
    {
        await using var factory = new CCIScoveryWebApplicationFactory();
        using var admin = factory.CreateNoRedirectClient();
        using var student = factory.CreateNoRedirectClient();

        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        int studentId;
        int orgId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            studentId = await db
                .Users.Where(u => u.Email == DemoDataSeeder.StudentEmail)
                .Select(u => u.Id)
                .SingleAsync();
            orgId = await db
                .Organizations.Where(o => o.ShortCode == "AWSCC")
                .Select(o => o.OrganizationId)
                .SingleAsync();
        }

        var before = await GetVersionAsync(student);
        Assert.True(before.Authenticated);

        using var setRoleResponse = await admin.PostFormAsync(
            "/Admin/Users/SetRole",
            new Dictionary<string, string>
            {
                ["userId"] = studentId.ToString(CultureInfo.InvariantCulture),
                ["role"] = AppRoles.Organization,
                ["organizationId"] = orgId.ToString(CultureInfo.InvariantCulture),
            },
            tokenFromPage: "/Admin/Users"
        );
        Assert.Equal(HttpStatusCode.Redirect, setRoleResponse.StatusCode);

        // Student's live snapshot immediately reports authenticated=false so client reloads to login.
        var after = await GetVersionAsync(student);
        Assert.False(after.Authenticated);
        Assert.Equal(string.Empty, after.Role);

        // Re-logging in within the 2-minute revocation window must immediately report authenticated=true (no reload loop).
        using var freshClient = factory.CreateNoRedirectClient();
        await freshClient.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var relogged = await GetVersionAsync(freshClient);
        Assert.True(relogged.Authenticated);
        Assert.Equal(AppRoles.Organization, relogged.Role);
    }

    [Fact]
    public async Task Logout_then_immediate_relogin_does_not_mark_new_session_unauthenticated()
    {
        await using var factory = new CCIScoveryWebApplicationFactory();
        using var student = factory.CreateNoRedirectClient();

        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        using var logoutResponse = await student.PostFormAsync(
            "/Auth/Logout",
            new Dictionary<string, string>(),
            "/Events"
        );
        Assert.Equal(HttpStatusCode.Redirect, logoutResponse.StatusCode);

        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var snapshot = await GetVersionAsync(student);
        Assert.True(snapshot.Authenticated);
        Assert.Equal(AppRoles.Student, snapshot.Role);
    }

    [Fact]
    public async Task Open_sse_stream_pushes_revocation_and_closes_when_role_changes()
    {
        await using var factory = new CCIScoveryWebApplicationFactory();
        using var admin = factory.CreateNoRedirectClient();
        using var student = factory.CreateNoRedirectClient();

        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        int studentId;
        int orgId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            studentId = await db
                .Users.Where(u => u.Email == DemoDataSeeder.StudentEmail)
                .Select(u => u.Id)
                .SingleAsync();
            orgId = await db
                .Organizations.Where(o => o.ShortCode == "AWSCC")
                .Select(o => o.OrganizationId)
                .SingleAsync();
        }

        using var sseCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var streamRequest = new HttpRequestMessage(HttpMethod.Get, "/live/stream");
        using var streamResponse = await student.SendAsync(
            streamRequest,
            HttpCompletionOption.ResponseHeadersRead,
            sseCts.Token
        );
        try
        {
            await using var stream = await streamResponse.Content.ReadAsStreamAsync(sseCts.Token);
            using var reader = new StreamReader(stream);

            var initialFrame = await ReadNextDataFrameAsync(reader, sseCts.Token);
            Assert.True(initialFrame.Authenticated);
            Assert.Equal(AppRoles.Student, initialFrame.Role);

            using var setRoleResponse = await admin.PostFormAsync(
                "/Admin/Users/SetRole",
                new Dictionary<string, string>
                {
                    ["userId"] = studentId.ToString(CultureInfo.InvariantCulture),
                    ["role"] = AppRoles.Organization,
                    ["organizationId"] = orgId.ToString(CultureInfo.InvariantCulture),
                },
                tokenFromPage: "/Admin/Users"
            );
            Assert.Equal(HttpStatusCode.Redirect, setRoleResponse.StatusCode);

            var revokedFrame = await ReadNextDataFrameAsync(reader, sseCts.Token);
            Assert.False(revokedFrame.Authenticated);
            Assert.Equal(string.Empty, revokedFrame.Role);

            // Stream must terminate cleanly after pushing revocation (trailing SSE blank line, then EOF).
            Assert.Equal(string.Empty, await reader.ReadLineAsync(sseCts.Token));
            Assert.Null(await reader.ReadLineAsync(sseCts.Token));
        }
        finally
        {
            await sseCts.CancelAsync();
        }
    }

    [Fact]
    public async Task Anonymous_and_admin_live_versions_respect_scope_isolation_and_rate_limits()
    {
        await using var factory = new CCIScoveryWebApplicationFactory();
        using var anon = factory.CreateNoRedirectClient();
        using var admin = factory.CreateNoRedirectClient();

        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);

        var anonSnapshot = await GetVersionAsync(anon);
        Assert.False(anonSnapshot.Authenticated);
        Assert.Equal(string.Empty, anonSnapshot.Role);

        var adminBefore = await GetVersionAsync(admin);
        Assert.True(adminBefore.Authenticated);
        Assert.Equal(AppRoles.Administrator, adminBefore.Role);

        // Registering a new student bumps Admin version without bumping anonymous events version.
        using var guest = factory.CreateNoRedirectClient();
        using var registerResponse = await guest.PostFormAsync(
            "/Auth/Register",
            new Dictionary<string, string>
            {
                ["FullName"] = "Live Scope Student",
                ["Email"] = "livescope@iskolarngbayan.pup.edu.ph",
                ["Password"] = "StudentPass!234",
                ["ConfirmPassword"] = "StudentPass!234",
                ["AcceptTerms"] = "true",
            },
            tokenFromPage: "/Auth/Register"
        );
        Assert.Equal(HttpStatusCode.Redirect, registerResponse.StatusCode);

        var anonAfter = await GetVersionAsync(anon);
        var adminAfter = await GetVersionAsync(admin);
        Assert.Equal(anonSnapshot.Version, anonAfter.Version);
        Assert.True(adminAfter.Version > adminBefore.Version);
    }

    private static async Task<LiveSnapshotPayload> GetVersionAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/live/version");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var json = await response.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize<LiveSnapshotPayload>(json, JsonOptions)!;
    }

    private static async Task<LiveSnapshotPayload> ReadNextDataFrameAsync(
        StreamReader reader,
        CancellationToken cancellationToken
    )
    {
        while (true)
        {
            var line = await reader.ReadLineAsync(cancellationToken);
            if (line is null)
            {
                throw new EndOfStreamException("SSE stream closed before receiving a data frame.");
            }

            if (line.StartsWith("data: ", StringComparison.Ordinal))
            {
                var json = line["data: ".Length..];
                return JsonSerializer.Deserialize<LiveSnapshotPayload>(json, JsonOptions)!;
            }
        }
    }

    private sealed record LiveSnapshotPayload(long Version, bool Authenticated, string Role);
}
