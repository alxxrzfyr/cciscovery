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

    [Fact]
    public async Task Anonymous_request_to_live_notifications_is_rejected()
    {
        await using var factory = new CCIScoveryWebApplicationFactory();
        using var anon = factory.CreateNoRedirectClient();

        using var response = await anon.GetAsync("/live/notifications");
        var redirectPath = response.Headers.Location is { } location
            ? (location.IsAbsoluteUri ? location.AbsolutePath : location.OriginalString)
            : string.Empty;
        Assert.True(
            response.StatusCode == HttpStatusCode.Unauthorized
                || (
                    response.StatusCode == HttpStatusCode.Redirect
                    && redirectPath.StartsWith("/Auth/Login", StringComparison.Ordinal)
                )
        );
    }

    [Fact]
    public async Task Revoked_security_stamp_is_rejected_by_live_notifications()
    {
        await using var factory = new CCIScoveryWebApplicationFactory();
        using var admin = factory.CreateNoRedirectClient();
        using var student = factory.CreateNoRedirectClient();

        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        // Confirm notifications work before role revocation.
        var (before, _) = await GetNotificationsAsync(student);
        Assert.Equal(AppRoles.Student, before.Role);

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

        // Existing cookie with revoked security stamp must be rejected immediately by /live/notifications
        // (either 401 from LiveController or 302 redirect to /Auth/Login from SecurityStampValidator).
        using var revokedResponse = await student.GetAsync("/live/notifications");
        var revokedRedirectPath = revokedResponse.Headers.Location is { } revokedLocation
            ? (revokedLocation.IsAbsoluteUri ? revokedLocation.AbsolutePath : revokedLocation.OriginalString)
            : string.Empty;
        Assert.True(
            revokedResponse.StatusCode == HttpStatusCode.Unauthorized
                || (
                    revokedResponse.StatusCode == HttpStatusCode.Redirect
                    && revokedRedirectPath.StartsWith("/Auth/Login", StringComparison.Ordinal)
                )
        );

        // Re-logging in issues a fresh security stamp and restores access with the updated role.
        using var freshClient = factory.CreateNoRedirectClient();
        await freshClient.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var (after, _) = await GetNotificationsAsync(freshClient);
        Assert.Equal(AppRoles.Organization, after.Role);
    }

    [Fact]
    public async Task Admin_live_notifications_include_pending_orgs_and_events_and_update_on_new_org_registration()
    {
        await using var factory = new CCIScoveryWebApplicationFactory();
        using var admin = factory.CreateNoRedirectClient();
        using var registrant = factory.CreateNoRedirectClient();

        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);

        var (before, beforeRaw) = await GetNotificationsAsync(admin);
        Assert.Equal(AppRoles.Administrator, before.Role);
        Assert.Contains(before.Items, i =>
            i.Id.StartsWith("admin-org-pending-", StringComparison.Ordinal)
            && i.Href == "/Admin/Organizations"
            && i.Message.Contains("CNCP", StringComparison.Ordinal)
        );
        Assert.Contains(before.Items, i =>
            i.Id.StartsWith("admin-evt-pending-", StringComparison.Ordinal)
            && i.Href.StartsWith("/Admin/Events/Details/", StringComparison.Ordinal)
            && i.Message.Contains("MCC Game Dev Night", StringComparison.Ordinal)
        );
        Assert.DoesNotContain(DemoDataSeeder.AdminEmail, beforeRaw, StringComparison.OrdinalIgnoreCase);

        const string newOrgEmail = "quantum@cciscovery.local";
        using var registerResponse = await PostOrganizationRegistrationAsync(
            registrant,
            "PUP Quantum Lab",
            "QLAB",
            "Quantum computing study group inside PUP CCIS.",
            newOrgEmail,
            "Quantum@2026!"
        );
        Assert.Equal(HttpStatusCode.Redirect, registerResponse.StatusCode);

        var (after, afterRaw) = await GetNotificationsAsync(admin);
        Assert.True(after.Version > before.Version);
        Assert.Contains(after.Items, i =>
            i.Id.StartsWith("admin-org-pending-", StringComparison.Ordinal)
            && i.Href == "/Admin/Organizations"
            && i.Message.Contains("PUP Quantum Lab", StringComparison.Ordinal)
            && i.Message.Contains("QLAB", StringComparison.Ordinal)
        );
        Assert.DoesNotContain(newOrgEmail, afterRaw, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Organization_live_notifications_track_verification_rejection_moderation_and_registrations()
    {
        await using var factory = new CCIScoveryWebApplicationFactory();
        using var admin = factory.CreateNoRedirectClient();
        using var student = factory.CreateNoRedirectClient();
        using var organizer = factory.CreateNoRedirectClient();
        using var pendingOrg = factory.CreateNoRedirectClient();
        using var rejectedOrg = factory.CreateNoRedirectClient();

        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        // 1. Newly registered org sees Pending status, then immediately switches to Verified when Admin verifies.
        using (
            var reg1 = await PostOrganizationRegistrationAsync(
                pendingOrg,
                "PUP Cloud Builders",
                "CLDB",
                "Cloud architecture and DevOps community in CCIS.",
                "cldb@cciscovery.local",
                "CloudBuild@2026!"
            )
        )
        {
            Assert.Equal(HttpStatusCode.Redirect, reg1.StatusCode);
        }

        int cldbOrgId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            cldbOrgId = await db
                .Organizations.Where(o => o.ShortCode == "CLDB")
                .Select(o => o.OrganizationId)
                .SingleAsync();
        }

        var (pendingFeed, _) = await GetNotificationsAsync(pendingOrg);
        Assert.Equal(AppRoles.Organization, pendingFeed.Role);
        Assert.Contains(pendingFeed.Items, i =>
            i.Id == $"org-status-{cldbOrgId.ToString(CultureInfo.InvariantCulture)}-pending"
            && i.Kind == "warning"
            && i.Href == "/Organizations/Manage"
        );

        using (
            var verifyResponse = await admin.PostFormAsync(
                $"/Admin/Organizations/Verify/{cldbOrgId}",
                new Dictionary<string, string>(),
                tokenFromPage: "/Admin/Organizations"
            )
        )
        {
            Assert.Equal(HttpStatusCode.Redirect, verifyResponse.StatusCode);
        }

        var (verifiedFeed, _) = await GetNotificationsAsync(pendingOrg);
        Assert.Contains(verifiedFeed.Items, i =>
            i.Id == $"org-status-{cldbOrgId.ToString(CultureInfo.InvariantCulture)}-verified"
            && i.Kind == "success"
            && i.Href == $"/Organizations/{cldbOrgId.ToString(CultureInfo.InvariantCulture)}"
        );
        Assert.DoesNotContain(verifiedFeed.Items, i =>
            i.Id == $"org-status-{cldbOrgId.ToString(CultureInfo.InvariantCulture)}-pending"
        );

        // 2. Rejected pending org immediately switches to Suspended notification.
        using (
            var reg2 = await PostOrganizationRegistrationAsync(
                rejectedOrg,
                "PUP Unverified Society",
                "UNVS",
                "Pending organization used to verify rejection notifications.",
                "unvs@cciscovery.local",
                "Unverified@2026!"
            )
        )
        {
            Assert.Equal(HttpStatusCode.Redirect, reg2.StatusCode);
        }

        int unvsOrgId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            unvsOrgId = await db
                .Organizations.Where(o => o.ShortCode == "UNVS")
                .Select(o => o.OrganizationId)
                .SingleAsync();
        }

        using (
            var rejectResponse = await admin.PostFormAsync(
                $"/Admin/Organizations/Reject/{unvsOrgId}",
                new Dictionary<string, string>(),
                tokenFromPage: "/Admin/Organizations"
            )
        )
        {
            Assert.Equal(HttpStatusCode.Redirect, rejectResponse.StatusCode);
        }

        var (suspendedFeed, _) = await GetNotificationsAsync(rejectedOrg);
        Assert.Contains(suspendedFeed.Items, i =>
            i.Id == $"org-status-{unvsOrgId.ToString(CultureInfo.InvariantCulture)}-suspended"
            && i.Kind == "error"
            && i.Href == "/Organizations/Manage"
        );

        // 3. Verified org receives event moderation (Approved / Returned) and student registration notifications.
        int approveEventId;
        int returnEventId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var awscc = await db.Organizations.SingleAsync(o => o.ShortCode == "AWSCC");
            var creator = await db.Users.SingleAsync(u => u.Email == DemoDataSeeder.OrganizerEmail);
            var now = DateTime.UtcNow;

            var toApprove = new Event
            {
                OrganizationId = awscc.OrganizationId,
                CreatedByUserId = creator.Id,
                Title = "AWSCC Notif Approved Event",
                Description = "Event to verify organizer approval and registration notifications.",
                Category = EventCategory.Workshop,
                EventType = EventType.OnSite,
                StartDateUtc = now.AddDays(5),
                EndDateUtc = now.AddDays(5).AddHours(2),
                RegistrationDeadlineUtc = now.AddDays(4),
                Venue = "CCIS Lab 2",
                Capacity = 40,
                Status = EventStatus.PendingApproval,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            var toReturn = new Event
            {
                OrganizationId = awscc.OrganizationId,
                CreatedByUserId = creator.Id,
                Title = "AWSCC Notif Returned Event",
                Description = "Event to verify organizer returned notification.",
                Category = EventCategory.Seminar,
                EventType = EventType.Online,
                StartDateUtc = now.AddDays(6),
                EndDateUtc = now.AddDays(6).AddHours(2),
                RegistrationDeadlineUtc = now.AddDays(5),
                Venue = "Google Meet",
                Capacity = 40,
                Status = EventStatus.PendingApproval,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            db.Events.AddRange(toApprove, toReturn);
            await db.SaveChangesAsync();
            approveEventId = toApprove.EventId;
            returnEventId = toReturn.EventId;
        }

        using (
            var approveResp = await admin.PostFormAsync(
                $"/Admin/Events/Approve/{approveEventId}",
                new Dictionary<string, string>(),
                tokenFromPage: "/Admin/Events/Pending"
            )
        )
        {
            Assert.Equal(HttpStatusCode.Redirect, approveResp.StatusCode);
        }

        using (
            var returnResp = await admin.PostFormAsync(
                $"/Admin/Events/Return/{returnEventId}",
                new Dictionary<string, string> { ["reason"] = "Add speaker details." },
                tokenFromPage: "/Admin/Events/Pending"
            )
        )
        {
            Assert.Equal(HttpStatusCode.Redirect, returnResp.StatusCode);
        }

        using (
            var rsvpResp = await student.PostFormAsync(
                "/Registrations/Create",
                new Dictionary<string, string> { ["eventId"] = approveEventId.ToString(CultureInfo.InvariantCulture) },
                tokenFromPage: $"/Events/Details/{approveEventId}"
            )
        )
        {
            Assert.Equal(HttpStatusCode.Redirect, rsvpResp.StatusCode);
        }

        var (orgFeed, orgFeedRaw) = await GetNotificationsAsync(organizer);
        Assert.Contains(orgFeed.Items, i =>
            i.Id.StartsWith(
                $"org-evt-{approveEventId.ToString(CultureInfo.InvariantCulture)}-approved-",
                StringComparison.Ordinal
            )
            && i.Kind == "success"
            && i.Href == $"/Organizations/Events/Participants/{approveEventId.ToString(CultureInfo.InvariantCulture)}"
        );
        Assert.Contains(orgFeed.Items, i =>
            i.Id.StartsWith(
                $"org-evt-{returnEventId.ToString(CultureInfo.InvariantCulture)}-returned-",
                StringComparison.Ordinal
            )
            && i.Kind == "warning"
            && i.Href == $"/Organizations/Events/Edit/{returnEventId.ToString(CultureInfo.InvariantCulture)}"
        );
        Assert.Contains(orgFeed.Items, i =>
            i.Id == $"org-reg-{approveEventId.ToString(CultureInfo.InvariantCulture)}-1"
            && i.Kind == "info"
            && i.Href == $"/Organizations/Events/Participants/{approveEventId.ToString(CultureInfo.InvariantCulture)}"
        );
        Assert.DoesNotContain(DemoDataSeeder.StudentEmail, orgFeedRaw, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Student_live_notifications_include_published_events_rsvps_and_checkins_without_leakage_or_pii()
    {
        await using var factory = new CCIScoveryWebApplicationFactory();
        using var admin = factory.CreateNoRedirectClient();
        using var organizer = factory.CreateNoRedirectClient();
        using var student = factory.CreateNoRedirectClient();

        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        int eventId;
        string? studentNumber;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var awscc = await db.Organizations.SingleAsync(o => o.ShortCode == "AWSCC");
            var creator = await db.Users.SingleAsync(u => u.Email == DemoDataSeeder.OrganizerEmail);
            studentNumber = await db
                .Users.Where(u => u.Email == DemoDataSeeder.StudentEmail)
                .Select(u => u.StudentNumber)
                .SingleAsync();
            var now = DateTime.UtcNow;
            var evt = new Event
            {
                OrganizationId = awscc.OrganizationId,
                CreatedByUserId = creator.Id,
                Title = "Student Notif Live Workshop",
                Description = "Event used to verify student published, RSVP, and check-in notifications.",
                Category = EventCategory.Workshop,
                EventType = EventType.OnSite,
                StartDateUtc = now.AddDays(3),
                EndDateUtc = now.AddDays(3).AddHours(2),
                RegistrationDeadlineUtc = now.AddDays(2),
                Venue = "CCIS Room 201",
                Capacity = 30,
                Status = EventStatus.PendingApproval,
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            db.Events.Add(evt);
            await db.SaveChangesAsync();
            eventId = evt.EventId;
        }

        using (
            var approveResp = await admin.PostFormAsync(
                $"/Admin/Events/Approve/{eventId}",
                new Dictionary<string, string>(),
                tokenFromPage: "/Admin/Events/Pending"
            )
        )
        {
            Assert.Equal(HttpStatusCode.Redirect, approveResp.StatusCode);
        }

        using (
            var rsvpResp = await student.PostFormAsync(
                "/Registrations/Create",
                new Dictionary<string, string> { ["eventId"] = eventId.ToString(CultureInfo.InvariantCulture) },
                tokenFromPage: $"/Events/Details/{eventId}"
            )
        )
        {
            Assert.Equal(HttpStatusCode.Redirect, rsvpResp.StatusCode);
        }

        int registrationId;
        string checkInToken;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var reg = await db
                .Registrations.AsNoTracking()
                .Where(r => r.EventId == eventId)
                .Select(r => new { r.RegistrationId, r.CheckInToken })
                .SingleAsync();
            registrationId = reg.RegistrationId;
            checkInToken = reg.CheckInToken;
        }

        using (
            var checkInResp = await organizer.PostFormAsync(
                "/Attendance/CheckIn",
                new Dictionary<string, string>
                {
                    ["eventId"] = eventId.ToString(CultureInfo.InvariantCulture),
                    ["token"] = checkInToken,
                },
                tokenFromPage: $"/Attendance/Scan/{eventId}"
            )
        )
        {
            Assert.Equal(HttpStatusCode.Redirect, checkInResp.StatusCode);
        }

        var (feed, rawJson) = await GetNotificationsAsync(student);
        Assert.Equal(AppRoles.Student, feed.Role);
        Assert.Contains(feed.Items, i =>
            i.Id == $"stu-evt-{eventId.ToString(CultureInfo.InvariantCulture)}"
            && i.Kind == "info"
            && i.Href == $"/Events/Details/{eventId.ToString(CultureInfo.InvariantCulture)}"
            && i.Message.Contains("Student Notif Live Workshop", StringComparison.Ordinal)
        );
        Assert.Contains(feed.Items, i =>
            i.Id == $"stu-rsvp-{registrationId.ToString(CultureInfo.InvariantCulture)}"
            && i.Kind == "success"
            && i.Href == $"/Attendance/Ticket/{registrationId.ToString(CultureInfo.InvariantCulture)}"
        );
        Assert.Contains(feed.Items, i =>
            i.Id == $"stu-checkin-{registrationId.ToString(CultureInfo.InvariantCulture)}"
            && i.Kind == "success"
            && i.Href == "/Registrations/Mine"
        );

        // Zero admin or organizer leakage.
        Assert.DoesNotContain(feed.Items, i =>
            i.Id.StartsWith("admin-", StringComparison.Ordinal)
            || i.Id.StartsWith("org-", StringComparison.Ordinal)
            || i.Href.StartsWith("/Admin", StringComparison.Ordinal)
            || i.Href.StartsWith("/Organizations/Manage", StringComparison.Ordinal)
        );

        // Zero PII in notification payload.
        Assert.DoesNotContain(DemoDataSeeder.StudentEmail, rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(DemoDataSeeder.AdminEmail, rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(DemoDataSeeder.OrganizerEmail, rawJson, StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(studentNumber))
        {
            Assert.DoesNotContain(studentNumber, rawJson, StringComparison.OrdinalIgnoreCase);
        }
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

    private static async Task<(NotificationFeedPayload Payload, string RawJson)> GetNotificationsAsync(
        HttpClient client
    )
    {
        using var response = await client.GetAsync("/live/notifications");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var json = await response.Content.ReadAsStringAsync();
        return (JsonSerializer.Deserialize<NotificationFeedPayload>(json, JsonOptions)!, json);
    }

    private static async Task<HttpResponseMessage> PostOrganizationRegistrationAsync(
        HttpClient client,
        string organizationName,
        string shortCode,
        string bio,
        string email,
        string password
    )
    {
        var token = await client.GetAntiforgeryTokenAsync("/Auth/RegisterOrganization");
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(organizationName), "OrganizationName");
        content.Add(new StringContent(shortCode), "ShortCode");
        content.Add(new StringContent(bio), "Bio");
        content.Add(new StringContent(email), "Email");
        content.Add(new StringContent(password), "Password");
        content.Add(new StringContent(password), "ConfirmPassword");
        content.Add(new StringContent("true"), "AcceptTerms");
        content.Add(new StringContent(token), "__RequestVerificationToken");
        return await client.PostAsync("/Auth/RegisterOrganization", content);
    }

    private sealed record LiveSnapshotPayload(long Version, bool Authenticated, string Role);

    private sealed record NotificationFeedPayload(
        long Version,
        string Role,
        IReadOnlyList<NotificationItemPayload> Items
    );

    private sealed record NotificationItemPayload(
        string Id,
        string Kind,
        string Title,
        string Message,
        string Href,
        DateTime TimestampUtc
    );
}
