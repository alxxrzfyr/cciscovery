using System.Globalization;
using System.Net;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

public sealed class EventLifecycleIntegrationTests
{
    private const string LifecycleEventTitle = "M1 Lifecycle End-to-End Event";

    [Fact]
    public async Task Organizer_admin_and_student_complete_the_milestone_one_lifecycle()
    {
        using var factory = new CCIScoveryWebApplicationFactory();

        // 1. Organizer workspace exposes the create and profile links, then creates a draft event.
        var organizer = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var manageHtml = await organizer.GetStringAsync("/Organizations/Manage");
        Assert.Contains("/Organizations/Events/Create", manageHtml);
        Assert.Contains("/Organizations/Profile", manageHtml);

        var created = await organizer.PostFormAsync(
            "/Organizations/Events/Create",
            DraftFields(),
            "/Organizations/Events/Create"
        );
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        Assert.Contains("/Organizations/Manage", created.Headers.Location!.OriginalString);

        int eventId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var draft = await db.Events.AsNoTracking().SingleAsync(e => e.Title == LifecycleEventTitle);
            Assert.Equal(EventStatus.Draft, draft.Status);
            eventId = draft.EventId;
        }

        // 2. The draft stays hidden from public discovery.
        var anonymous = factory.CreateNoRedirectClient();
        Assert.DoesNotContain(LifecycleEventTitle, await anonymous.GetStringAsync("/"));
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/Events/Details/{eventId}")).StatusCode);

        // 3. Organizer submits the draft for moderation.
        var submitted = await organizer.PostFormAsync(
            $"/Organizations/Events/Submit/{eventId}",
            new Dictionary<string, string>(),
            "/Organizations/Manage"
        );
        Assert.Equal(HttpStatusCode.Redirect, submitted.StatusCode);
        Assert.Equal(EventStatus.PendingApproval, await EventStatusAsync(factory, eventId));

        // 4. Administrator reviews the queue and returns the event with a reason.
        var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        Assert.Contains("/Admin/Events/Pending", await admin.GetStringAsync("/Admin"));
        Assert.Contains(LifecycleEventTitle, await admin.GetStringAsync("/Admin/Events/Pending"));

        var returned = await admin.PostFormAsync(
            $"/Admin/Events/Return/{eventId}",
            new Dictionary<string, string> { ["reason"] = "Please describe the venue more clearly." },
            "/Admin/Events/Pending"
        );
        Assert.Equal(HttpStatusCode.Redirect, returned.StatusCode);
        Assert.Equal(EventStatus.Rejected, await EventStatusAsync(factory, eventId));

        // 5. Organizer edits the returned event and re-submits it.
        var edited = await organizer.PostFormAsync(
            $"/Organizations/Events/Edit/{eventId}",
            DraftFields(venue: "PUP Main Campus, CCIS Laboratory 3"),
            $"/Organizations/Events/Edit/{eventId}"
        );
        Assert.Equal(HttpStatusCode.Redirect, edited.StatusCode);

        var resubmitted = await organizer.PostFormAsync(
            $"/Organizations/Events/Submit/{eventId}",
            new Dictionary<string, string>(),
            "/Organizations/Manage"
        );
        Assert.Equal(HttpStatusCode.Redirect, resubmitted.StatusCode);
        Assert.Equal(EventStatus.PendingApproval, await EventStatusAsync(factory, eventId));

        // 6. Administrator approves the event.
        var approved = await admin.PostFormAsync(
            $"/Admin/Events/Approve/{eventId}",
            new Dictionary<string, string>(),
            "/Admin/Events/Pending"
        );
        Assert.Equal(HttpStatusCode.Redirect, approved.StatusCode);
        Assert.Equal(EventStatus.Approved, await EventStatusAsync(factory, eventId));

        // 7. The approved event becomes publicly discoverable.
        var landingHtml = await anonymous.GetStringAsync("/");
        Assert.Contains(LifecycleEventTitle, landingHtml);
        Assert.Contains("campus-title", landingHtml);
        Assert.Contains("href=\"/Events\"", landingHtml);
        var detailsUrl = $"/Events/Details/{eventId}";
        var eventListingHtml = await anonymous.GetStringAsync("/Events");
        Assert.Contains($"href=\"{detailsUrl}\"", eventListingHtml);
        Assert.DoesNotContain("campus-title", eventListingHtml);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/Events/Details/{eventId}")).StatusCode);
        var detailsHtml = await anonymous.GetStringAsync(detailsUrl);
        var returnQuery = $"?returnUrl={Uri.EscapeDataString(detailsUrl)}";
        Assert.Contains($"/Auth/Login{returnQuery}", detailsHtml);
        Assert.Contains($"/Auth/Register{returnQuery}", detailsHtml);
        Assert.Contains($"/Auth/Register{returnQuery}", await anonymous.GetStringAsync($"/Auth/Login{returnQuery}"));
        Assert.Contains($"/Auth/Login{returnQuery}", await anonymous.GetStringAsync($"/Auth/Register{returnQuery}"));

        // 8. Student registers from the event details page.
        var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var studentHomeRedirect = await student.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, studentHomeRedirect.StatusCode);
        Assert.Equal("/Events", studentHomeRedirect.Headers.Location!.OriginalString);
        Assert.Contains("My registrations", await student.GetStringAsync("/Events"));

        var beforeHtml = await student.GetStringAsync(detailsUrl);
        Assert.Contains("Register for this event", beforeHtml);
        Assert.Contains("5 of 5 seats left", beforeHtml);

        var registered = await student.PostFormAsync(
            "/Registrations/Create",
            new Dictionary<string, string> { ["eventId"] = eventId.ToString(CultureInfo.InvariantCulture) },
            detailsUrl
        );
        Assert.Equal(HttpStatusCode.Redirect, registered.StatusCode);

        // 9. Student sees the confirmed registration, decremented seats, and the list entry.
        var registeredHtml = await student.GetStringAsync(detailsUrl);
        Assert.Contains("Cancel registration", registeredHtml);
        Assert.Contains("4 of 5 seats left", registeredHtml);
        Assert.Contains(LifecycleEventTitle, await student.GetStringAsync("/Registrations/Mine"));

        // 10. Organizer sees the participant and the same seat count.
        var participantsHtml = await organizer.GetStringAsync($"/Organizations/Events/Participants/{eventId}");
        Assert.Contains("Demo Student", participantsHtml);
        Assert.Contains("Remaining seats: 4", participantsHtml);

        // 11. Student cancels, so the details page offers registration again and seats are restored.
        var registrationId = await RegistrationIdAsync(factory, eventId);
        var cancelled = await student.PostFormAsync(
            $"/Registrations/Cancel/{registrationId}",
            new Dictionary<string, string>(),
            detailsUrl
        );
        Assert.Equal(HttpStatusCode.Redirect, cancelled.StatusCode);

        var cancelledHtml = await student.GetStringAsync(detailsUrl);
        Assert.Contains("Register for this event", cancelledHtml);
        Assert.Contains("5 of 5 seats left", cancelledHtml);
    }

    [Fact]
    public async Task Milestone_two_moderation_bookmarks_schedule_and_attendance_flows_work_end_to_end()
    {
        using var factory = new CCIScoveryWebApplicationFactory();

        // 1. Admin dashboard exposes all three Milestone 2 management sections.
        var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var adminDashboardHtml = await admin.GetStringAsync("/Admin");
        Assert.Contains("/Admin/Events/Pending", adminDashboardHtml);
        Assert.Contains("/Admin/Organizations", adminDashboardHtml);
        Assert.Contains("/Admin/Users", adminDashboardHtml);

        // 2. Admin verifies a pending organization and manages a user role on /Admin/Users.
        int pendingOrgId;
        int studentUserId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            pendingOrgId = await db
                .Organizations.AsNoTracking()
                .Where(o => o.Status == OrganizationStatus.Pending)
                .Select(o => o.OrganizationId)
                .FirstAsync();
            studentUserId = await db
                .Users.AsNoTracking()
                .Where(u => u.Email == DemoDataSeeder.StudentEmail)
                .Select(u => u.Id)
                .SingleAsync();
        }

        var verified = await admin.PostFormAsync(
            $"/Admin/Organizations/Verify/{pendingOrgId}",
            new Dictionary<string, string>(),
            "/Admin/Organizations"
        );
        Assert.Equal(HttpStatusCode.Redirect, verified.StatusCode);

        var promoted = await admin.PostFormAsync(
            "/Admin/Users/SetRole",
            new Dictionary<string, string>
            {
                ["userId"] = studentUserId.ToString(CultureInfo.InvariantCulture),
                ["role"] = AppRoles.Organization,
                ["organizationId"] = pendingOrgId.ToString(CultureInfo.InvariantCulture),
            },
            "/Admin/Users"
        );
        Assert.Equal(HttpStatusCode.Redirect, promoted.StatusCode);

        var restored = await admin.PostFormAsync(
            "/Admin/Users/SetRole",
            new Dictionary<string, string>
            {
                ["userId"] = studentUserId.ToString(CultureInfo.InvariantCulture),
                ["role"] = AppRoles.Student,
                ["organizationId"] = string.Empty,
            },
            "/Admin/Users"
        );
        Assert.Equal(HttpStatusCode.Redirect, restored.StatusCode);

        // 3. Organizer creates, submits, and admin approves two overlapping events for schedule & attendance wiring.
        var organizer = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        var eventOneId = await CreateAndApproveEventAsync(
            factory,
            organizer,
            admin,
            "M2 Wired Primary Workshop",
            daysAhead: 12
        );
        var eventTwoId = await CreateAndApproveEventAsync(
            factory,
            organizer,
            admin,
            "M2 Wired Overlapping Seminar",
            daysAhead: 12
        );

        // 4. Student bookmarks one event, registers for the overlapping one, and sees the conflict on /Schedule.
        var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        var homeRedirect = await student.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, homeRedirect.StatusCode);
        Assert.Equal("/Events", homeRedirect.Headers.Location!.OriginalString);

        var homeHtml = await student.GetStringAsync("/Events");
        Assert.Contains("/Schedule", homeHtml);
        Assert.Contains("/Bookmarks/Mine", homeHtml);
        Assert.Contains("/Registrations/Mine", homeHtml);

        var bookmarked = await student.PostFormAsync(
            "/Bookmarks/Toggle",
            new Dictionary<string, string>
            {
                ["eventId"] = eventTwoId.ToString(CultureInfo.InvariantCulture),
                ["returnUrl"] = $"/Events/Details/{eventTwoId}",
            },
            $"/Events/Details/{eventTwoId}"
        );
        Assert.Equal(HttpStatusCode.Redirect, bookmarked.StatusCode);
        Assert.Contains("M2 Wired Overlapping Seminar", await student.GetStringAsync("/Bookmarks/Mine"));

        var registered = await student.PostFormAsync(
            "/Registrations/Create",
            new Dictionary<string, string>
            {
                ["eventId"] = eventOneId.ToString(CultureInfo.InvariantCulture),
                ["returnUrl"] = $"/Events/Details/{eventOneId}",
            },
            $"/Events/Details/{eventOneId}"
        );
        Assert.Equal(HttpStatusCode.Redirect, registered.StatusCode);

        var scheduleHtml = await student.GetStringAsync("/Schedule");
        Assert.Contains("M2 Wired Primary Workshop", scheduleHtml);
        Assert.Contains("M2 Wired Overlapping Seminar", scheduleHtml);
        Assert.Contains("Time conflict with:", scheduleHtml);

        // 5. Student opens the QR attendance ticket linked from both Event Details and My Registrations.
        var registrationId = await RegistrationIdAsync(factory, eventOneId);
        var ticketUrl = $"/Attendance/Ticket/{registrationId}";
        Assert.Contains(ticketUrl, await student.GetStringAsync($"/Events/Details/{eventOneId}"));
        Assert.Contains(ticketUrl, await student.GetStringAsync("/Registrations/Mine"));

        string checkInToken;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            checkInToken = await db
                .Registrations.AsNoTracking()
                .Where(r => r.RegistrationId == registrationId)
                .Select(r => r.CheckInToken)
                .SingleAsync();
        }

        var ticketHtml = await student.GetStringAsync(ticketUrl);
        Assert.Contains(checkInToken, ticketHtml);
        Assert.Contains("/Registrations/Mine", ticketHtml);

        // 6. Organizer navigates from Manage and Participants to Scan, checks in the token, and verifies idempotency.
        var scanUrl = $"/Attendance/Scan/{eventOneId}";
        Assert.Contains(scanUrl, await organizer.GetStringAsync("/Organizations/Manage"));
        Assert.Contains(scanUrl, await organizer.GetStringAsync($"/Organizations/Events/Participants/{eventOneId}"));

        var firstCheckIn = await organizer.PostFormAsync(
            "/Attendance/CheckIn",
            new Dictionary<string, string>
            {
                ["eventId"] = eventOneId.ToString(CultureInfo.InvariantCulture),
                ["token"] = checkInToken,
            },
            scanUrl
        );
        Assert.Equal(HttpStatusCode.Redirect, firstCheckIn.StatusCode);
        var afterFirstScanHtml = await organizer.GetStringAsync(scanUrl);
        Assert.Contains("Attendance recorded.", afterFirstScanHtml);
        Assert.Contains("Checked in: 1 of 1", afterFirstScanHtml);

        var participantsHtml = await organizer.GetStringAsync($"/Organizations/Events/Participants/{eventOneId}");
        Assert.Contains("Present", participantsHtml);

        var repeatCheckIn = await organizer.PostFormAsync(
            "/Attendance/CheckIn",
            new Dictionary<string, string>
            {
                ["eventId"] = eventOneId.ToString(CultureInfo.InvariantCulture),
                ["token"] = checkInToken,
            },
            scanUrl
        );
        Assert.Equal(HttpStatusCode.Redirect, repeatCheckIn.StatusCode);
        Assert.Contains("already checked in", await organizer.GetStringAsync(scanUrl));
    }

    private static async Task<int> CreateAndApproveEventAsync(
        CCIScoveryWebApplicationFactory factory,
        HttpClient organizer,
        HttpClient admin,
        string title,
        int daysAhead
    )
    {
        var startLocal = DateTime.UtcNow.AddHours(8).AddDays(daysAhead);
        var fields = new Dictionary<string, string>
        {
            ["Title"] = title,
            ["Description"] = "An end-to-end Milestone 2 event for integration wiring verification.",
            ["Category"] = nameof(EventCategory.Workshop),
            ["EventType"] = nameof(EventType.OnSite),
            ["StartDateLocal"] = startLocal.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
            ["EndDateLocal"] = startLocal.AddHours(2).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
            ["RegistrationDeadlineLocal"] = startLocal
                .AddDays(-1)
                .ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
            ["Venue"] = "PUP Main Campus, CCIS Room 402",
            ["VenueMapUrl"] = "https://maps.example.com/m2-wired",
            ["Capacity"] = "10",
        };

        var created = await organizer.PostFormAsync(
            "/Organizations/Events/Create",
            fields,
            "/Organizations/Events/Create"
        );
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);

        int eventId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            eventId = await db.Events.AsNoTracking().Where(e => e.Title == title).Select(e => e.EventId).SingleAsync();
        }

        var submitted = await organizer.PostFormAsync(
            $"/Organizations/Events/Submit/{eventId}",
            new Dictionary<string, string>(),
            "/Organizations/Manage"
        );
        Assert.Equal(HttpStatusCode.Redirect, submitted.StatusCode);

        var approved = await admin.PostFormAsync(
            $"/Admin/Events/Approve/{eventId}",
            new Dictionary<string, string>(),
            "/Admin/Events/Pending"
        );
        Assert.Equal(HttpStatusCode.Redirect, approved.StatusCode);

        return eventId;
    }

    private static Dictionary<string, string> DraftFields(string venue = "PUP Main Campus, CCIS Computer Laboratory 2")
    {
        // Organizer input is Philippine time, so shift the wall clock by UTC+8 before formatting.
        var startLocal = DateTime.UtcNow.AddHours(8).AddDays(10);
        return new()
        {
            ["Title"] = LifecycleEventTitle,
            ["Description"] = "An end-to-end Milestone 1 lifecycle event created through the organizer workspace.",
            ["Category"] = nameof(EventCategory.Workshop),
            ["EventType"] = nameof(EventType.OnSite),
            ["StartDateLocal"] = startLocal.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
            ["EndDateLocal"] = startLocal.AddHours(3).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
            ["RegistrationDeadlineLocal"] = startLocal
                .AddDays(-1)
                .ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
            ["Venue"] = venue,
            ["VenueMapUrl"] = "https://maps.example.com/m1-lifecycle",
            ["Capacity"] = "5",
        };
    }

    private static async Task<EventStatus> EventStatusAsync(CCIScoveryWebApplicationFactory factory, int eventId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Events.AsNoTracking().Where(e => e.EventId == eventId).Select(e => e.Status).SingleAsync();
    }

    private static async Task<int> RegistrationIdAsync(CCIScoveryWebApplicationFactory factory, int eventId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db
            .Registrations.AsNoTracking()
            .Where(r => r.EventId == eventId)
            .Select(r => r.RegistrationId)
            .SingleAsync();
    }
}
