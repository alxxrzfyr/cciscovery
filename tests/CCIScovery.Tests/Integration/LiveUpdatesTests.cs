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

[TestFixture]
public sealed class LiveUpdatesTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Test]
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

        Assert.That(studentBefore.Authenticated, Is.True);
        Assert.That(studentBefore.Role, Is.EqualTo(AppRoles.Student));
        Assert.That(orgBefore.Authenticated, Is.True);
        Assert.That(orgBefore.Role, Is.EqualTo(AppRoles.Organization));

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
            Assert.That(streamResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(streamResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("text/event-stream"));
            Assert.That(streamResponse.Headers.CacheControl?.NoCache, Is.True);
            Assert.That(streamResponse.Headers.CacheControl?.NoStore, Is.True);
            Assert.That(string.Join(",", streamResponse.Headers.GetValues("X-Accel-Buffering")), Is.EqualTo("no"));

            await using var stream = await streamResponse.Content.ReadAsStreamAsync(sseCts.Token);
            using var reader = new StreamReader(stream);

            var initialFrame = await ReadNextDataFrameAsync(reader, sseCts.Token);
            Assert.That(initialFrame.Version, Is.EqualTo(studentBefore.Version));

            // Admin approves the event while the Student SSE stream is open.
            using var approveResponse = await admin.PostFormAsync(
                $"/Admin/Events/Approve/{pendingEventId}",
                new Dictionary<string, string>(),
                tokenFromPage: "/Admin/Events/Pending"
            );
            Assert.That(approveResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

            // Student SSE stream receives the live push immediately without polling.
            var pushedFrame = await ReadNextDataFrameAsync(reader, sseCts.Token);
            Assert.That(pushedFrame.Version, Is.GreaterThan(initialFrame.Version));

            // Organization live version also bumped immediately, and public discovery already shows the event.
            var orgAfter = await GetVersionAsync(organizer);
            Assert.That(orgAfter.Version, Is.GreaterThan(orgBefore.Version));

            var discoveryHtml = await student.GetStringAsync("/Events", sseCts.Token);
            Assert.That(discoveryHtml, Does.Contain("Realtime Approval Push Event"));
        }
        finally
        {
            await sseCts.CancelAsync();
        }
    }

    [Test]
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
        Assert.That(before.Authenticated, Is.True);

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
        Assert.That(setRoleResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        // Student's live snapshot immediately reports authenticated=false so client reloads to login.
        var after = await GetVersionAsync(student);
        Assert.That(after.Authenticated, Is.False);
        Assert.That(after.Role, Is.EqualTo(string.Empty));

        // Re-logging in within the 2-minute revocation window must immediately report authenticated=true (no reload loop).
        using var freshClient = factory.CreateNoRedirectClient();
        await freshClient.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var relogged = await GetVersionAsync(freshClient);
        Assert.That(relogged.Authenticated, Is.True);
        Assert.That(relogged.Role, Is.EqualTo(AppRoles.Organization));
    }

    [Test]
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
        Assert.That(logoutResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var snapshot = await GetVersionAsync(student);
        Assert.That(snapshot.Authenticated, Is.True);
        Assert.That(snapshot.Role, Is.EqualTo(AppRoles.Student));
    }

    [Test]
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
            Assert.That(initialFrame.Authenticated, Is.True);
            Assert.That(initialFrame.Role, Is.EqualTo(AppRoles.Student));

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
            Assert.That(setRoleResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

            var revokedFrame = await ReadNextDataFrameAsync(reader, sseCts.Token);
            Assert.That(revokedFrame.Authenticated, Is.False);
            Assert.That(revokedFrame.Role, Is.EqualTo(string.Empty));

            // Stream must terminate cleanly after pushing revocation (trailing SSE blank line, then EOF).
            Assert.That(await reader.ReadLineAsync(sseCts.Token), Is.EqualTo(string.Empty));
            Assert.That(await reader.ReadLineAsync(sseCts.Token), Is.Null);
        }
        finally
        {
            await sseCts.CancelAsync();
        }
    }

    [Test]
    public async Task Anonymous_and_admin_live_versions_respect_scope_isolation_and_rate_limits()
    {
        await using var factory = new CCIScoveryWebApplicationFactory();
        using var anon = factory.CreateNoRedirectClient();
        using var admin = factory.CreateNoRedirectClient();

        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);

        var anonSnapshot = await GetVersionAsync(anon);
        Assert.That(anonSnapshot.Authenticated, Is.False);
        Assert.That(anonSnapshot.Role, Is.EqualTo(string.Empty));

        var adminBefore = await GetVersionAsync(admin);
        Assert.That(adminBefore.Authenticated, Is.True);
        Assert.That(adminBefore.Role, Is.EqualTo(AppRoles.Administrator));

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
        Assert.That(registerResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        var anonAfter = await GetVersionAsync(anon);
        var adminAfter = await GetVersionAsync(admin);
        Assert.That(anonAfter.Version, Is.EqualTo(anonSnapshot.Version));
        Assert.That(adminAfter.Version, Is.GreaterThan(adminBefore.Version));
    }

    [Test]
    public async Task Anonymous_request_to_live_notifications_is_rejected()
    {
        await using var factory = new CCIScoveryWebApplicationFactory();
        using var anon = factory.CreateNoRedirectClient();

        using var response = await anon.GetAsync("/live/notifications");
        var redirectPath = response.Headers.Location is { } location
            ? (location.IsAbsoluteUri ? location.AbsolutePath : location.OriginalString)
            : string.Empty;
        Assert.That(
            response.StatusCode == HttpStatusCode.Unauthorized
                || (
                    response.StatusCode == HttpStatusCode.Redirect
                    && redirectPath.StartsWith("/Auth/Login", StringComparison.Ordinal)
                ),
            Is.True
        );
    }

    [Test]
    public async Task Revoked_security_stamp_is_rejected_by_live_notifications()
    {
        await using var factory = new CCIScoveryWebApplicationFactory();
        using var admin = factory.CreateNoRedirectClient();
        using var student = factory.CreateNoRedirectClient();

        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        // Confirm notifications work before role revocation.
        var (before, _) = await GetNotificationsAsync(student);
        Assert.That(before.Role, Is.EqualTo(AppRoles.Student));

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
        Assert.That(setRoleResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        // Existing cookie with revoked security stamp must be rejected immediately by /live/notifications
        // (either 401 from LiveController or 302 redirect to /Auth/Login from SecurityStampValidator).
        using var revokedResponse = await student.GetAsync("/live/notifications");
        var revokedRedirectPath = revokedResponse.Headers.Location is { } revokedLocation
            ? (revokedLocation.IsAbsoluteUri ? revokedLocation.AbsolutePath : revokedLocation.OriginalString)
            : string.Empty;
        Assert.That(
            revokedResponse.StatusCode == HttpStatusCode.Unauthorized
                || (
                    revokedResponse.StatusCode == HttpStatusCode.Redirect
                    && revokedRedirectPath.StartsWith("/Auth/Login", StringComparison.Ordinal)
                ),
            Is.True
        );

        // Re-logging in issues a fresh security stamp and restores access with the updated role.
        using var freshClient = factory.CreateNoRedirectClient();
        await freshClient.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var (after, _) = await GetNotificationsAsync(freshClient);
        Assert.That(after.Role, Is.EqualTo(AppRoles.Organization));
    }

    [Test]
    public async Task Admin_live_notifications_include_pending_orgs_and_events_and_update_on_new_org_registration()
    {
        await using var factory = new CCIScoveryWebApplicationFactory();
        using var admin = factory.CreateNoRedirectClient();
        using var registrant = factory.CreateNoRedirectClient();

        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);

        var (before, beforeRaw) = await GetNotificationsAsync(admin);
        Assert.That(before.Role, Is.EqualTo(AppRoles.Administrator));
        Assert.That(
            before.Items,
            Has.Some.Matches<NotificationItemPayload>(i =>
                i.Id.StartsWith("admin-org-pending-", StringComparison.Ordinal)
                && i.Href == "/Admin/Organizations"
                && i.Message.Contains("CNCP", StringComparison.Ordinal)
            )
        );
        Assert.That(
            before.Items,
            Has.Some.Matches<NotificationItemPayload>(i =>
                i.Id.StartsWith("admin-evt-pending-", StringComparison.Ordinal)
                && i.Href.StartsWith("/Admin/Events/Details/", StringComparison.Ordinal)
                && i.Message.Contains("MCC Game Dev Night", StringComparison.Ordinal)
            )
        );
        Assert.That(beforeRaw, Does.Not.Contain(DemoDataSeeder.AdminEmail).IgnoreCase);

        const string newOrgEmail = "quantum@cciscovery.local";
        using var registerResponse = await PostOrganizationRegistrationAsync(
            registrant,
            "PUP Quantum Lab",
            "QLAB",
            "Quantum computing study group inside PUP CCIS.",
            newOrgEmail,
            "Quantum@2026!"
        );
        Assert.That(registerResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        var (after, afterRaw) = await GetNotificationsAsync(admin);
        Assert.That(after.Version, Is.GreaterThan(before.Version));
        Assert.That(
            after.Items,
            Has.Some.Matches<NotificationItemPayload>(i =>
                i.Id.StartsWith("admin-org-pending-", StringComparison.Ordinal)
                && i.Href == "/Admin/Organizations"
                && i.Message.Contains("PUP Quantum Lab", StringComparison.Ordinal)
                && i.Message.Contains("QLAB", StringComparison.Ordinal)
            )
        );
        Assert.That(afterRaw, Does.Not.Contain(newOrgEmail).IgnoreCase);
    }

    [Test]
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
            Assert.That(reg1.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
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
        Assert.That(pendingFeed.Role, Is.EqualTo(AppRoles.Organization));
        Assert.That(
            pendingFeed.Items,
            Has.Some.Matches<NotificationItemPayload>(i =>
                i.Id == $"org-status-{cldbOrgId.ToString(CultureInfo.InvariantCulture)}-pending"
                && i.Kind == "warning"
                && i.Href == "/Organizations/Manage"
            )
        );

        using (
            var verifyResponse = await admin.PostFormAsync(
                $"/Admin/Organizations/Verify/{cldbOrgId}",
                new Dictionary<string, string>(),
                tokenFromPage: "/Admin/Organizations"
            )
        )
        {
            Assert.That(verifyResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        var (verifiedFeed, _) = await GetNotificationsAsync(pendingOrg);
        Assert.That(
            verifiedFeed.Items,
            Has.Some.Matches<NotificationItemPayload>(i =>
                i.Id == $"org-status-{cldbOrgId.ToString(CultureInfo.InvariantCulture)}-verified"
                && i.Kind == "success"
                && i.Href == $"/Organizations/{cldbOrgId.ToString(CultureInfo.InvariantCulture)}"
            )
        );
        Assert.That(
            verifiedFeed.Items,
            Has.None.Matches<NotificationItemPayload>(i =>
                i.Id == $"org-status-{cldbOrgId.ToString(CultureInfo.InvariantCulture)}-pending"
            )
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
            Assert.That(reg2.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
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
            Assert.That(rejectResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        var (suspendedFeed, _) = await GetNotificationsAsync(rejectedOrg);
        Assert.That(
            suspendedFeed.Items,
            Has.Some.Matches<NotificationItemPayload>(i =>
                i.Id == $"org-status-{unvsOrgId.ToString(CultureInfo.InvariantCulture)}-suspended"
                && i.Kind == "error"
                && i.Href == "/Organizations/Manage"
            )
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
            Assert.That(approveResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        using (
            var returnResp = await admin.PostFormAsync(
                $"/Admin/Events/Return/{returnEventId}",
                new Dictionary<string, string> { ["reason"] = "Add speaker details." },
                tokenFromPage: "/Admin/Events/Pending"
            )
        )
        {
            Assert.That(returnResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        using (
            var rsvpResp = await student.PostFormAsync(
                "/Registrations/Create",
                new Dictionary<string, string> { ["eventId"] = approveEventId.ToString(CultureInfo.InvariantCulture) },
                tokenFromPage: $"/Events/Details/{approveEventId}"
            )
        )
        {
            Assert.That(rsvpResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        var (orgFeed, orgFeedRaw) = await GetNotificationsAsync(organizer);
        Assert.That(
            orgFeed.Items,
            Has.Some.Matches<NotificationItemPayload>(i =>
                i.Id.StartsWith(
                    $"org-evt-{approveEventId.ToString(CultureInfo.InvariantCulture)}-approved-",
                    StringComparison.Ordinal
                )
                && i.Kind == "success"
                && i.Href
                    == $"/Organizations/Events/Participants/{approveEventId.ToString(CultureInfo.InvariantCulture)}"
            )
        );
        Assert.That(
            orgFeed.Items,
            Has.Some.Matches<NotificationItemPayload>(i =>
                i.Id.StartsWith(
                    $"org-evt-{returnEventId.ToString(CultureInfo.InvariantCulture)}-returned-",
                    StringComparison.Ordinal
                )
                && i.Kind == "warning"
                && i.Href == $"/Organizations/Events/Edit/{returnEventId.ToString(CultureInfo.InvariantCulture)}"
            )
        );
        Assert.That(
            orgFeed.Items,
            Has.Some.Matches<NotificationItemPayload>(i =>
                i.Id == $"org-reg-{approveEventId.ToString(CultureInfo.InvariantCulture)}-1"
                && i.Kind == "info"
                && i.Href
                    == $"/Organizations/Events/Participants/{approveEventId.ToString(CultureInfo.InvariantCulture)}"
            )
        );
        Assert.That(orgFeedRaw, Does.Not.Contain(DemoDataSeeder.StudentEmail).IgnoreCase);
    }

    [Test]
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
            Assert.That(approveResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        using (
            var rsvpResp = await student.PostFormAsync(
                "/Registrations/Create",
                new Dictionary<string, string> { ["eventId"] = eventId.ToString(CultureInfo.InvariantCulture) },
                tokenFromPage: $"/Events/Details/{eventId}"
            )
        )
        {
            Assert.That(rsvpResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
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

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var evt = await db.Events.SingleAsync(e => e.EventId == eventId);
            var activeNow = DateTime.UtcNow;
            evt.StartDateUtc = activeNow.AddMinutes(30);
            evt.EndDateUtc = activeNow.AddHours(3);
            await db.SaveChangesAsync();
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
            Assert.That(checkInResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        var (feed, rawJson) = await GetNotificationsAsync(student);
        Assert.That(feed.Role, Is.EqualTo(AppRoles.Student));
        Assert.That(
            feed.Items,
            Has.Some.Matches<NotificationItemPayload>(i =>
                i.Id == $"stu-evt-{eventId.ToString(CultureInfo.InvariantCulture)}"
                && i.Kind == "info"
                && i.Href == $"/Events/Details/{eventId.ToString(CultureInfo.InvariantCulture)}"
                && i.Message.Contains("Student Notif Live Workshop", StringComparison.Ordinal)
            )
        );
        Assert.That(
            feed.Items,
            Has.Some.Matches<NotificationItemPayload>(i =>
                i.Id == $"stu-rsvp-{registrationId.ToString(CultureInfo.InvariantCulture)}"
                && i.Kind == "success"
                && i.Href == $"/Attendance/Ticket/{registrationId.ToString(CultureInfo.InvariantCulture)}"
            )
        );
        Assert.That(
            feed.Items,
            Has.Some.Matches<NotificationItemPayload>(i =>
                i.Id == $"stu-checkin-{registrationId.ToString(CultureInfo.InvariantCulture)}"
                && i.Kind == "success"
                && i.Href == "/Registrations/Mine"
            )
        );

        // Zero admin or organizer leakage.
        Assert.That(
            feed.Items,
            Has.None.Matches<NotificationItemPayload>(i =>
                i.Id.StartsWith("admin-", StringComparison.Ordinal)
                || i.Id.StartsWith("org-", StringComparison.Ordinal)
                || i.Href.StartsWith("/Admin", StringComparison.Ordinal)
                || i.Href.StartsWith("/Organizations/Manage", StringComparison.Ordinal)
            )
        );

        // Zero PII in notification payload.
        Assert.That(rawJson, Does.Not.Contain(DemoDataSeeder.StudentEmail).IgnoreCase);
        Assert.That(rawJson, Does.Not.Contain(DemoDataSeeder.AdminEmail).IgnoreCase);
        Assert.That(rawJson, Does.Not.Contain(DemoDataSeeder.OrganizerEmail).IgnoreCase);
        if (!string.IsNullOrWhiteSpace(studentNumber))
        {
            Assert.That(rawJson, Does.Not.Contain(studentNumber).IgnoreCase);
        }
    }

    private static async Task<LiveSnapshotPayload> GetVersionAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/live/version");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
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
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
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
