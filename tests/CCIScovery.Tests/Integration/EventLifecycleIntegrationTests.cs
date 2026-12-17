using System.Globalization;
using System.Net;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

[TestFixture]
public sealed class EventLifecycleIntegrationTests
{
    private const string LifecycleEventTitle = "M1 Lifecycle End-to-End Event";

    [Test]
    public async Task Organizer_admin_and_student_complete_the_milestone_one_lifecycle()
    {
        using var factory = new CCIScoveryWebApplicationFactory();

        // 1. Organizer workspace exposes the create and profile links, then creates a draft event.
        var organizer = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var manageHtml = await organizer.GetStringAsync("/Organizations/Manage");
        Assert.That(manageHtml, Does.Contain("/Organizations/Events/Create"));
        Assert.That(manageHtml, Does.Contain("/Organizations/Profile"));

        var created = await organizer.PostFormAsync(
            "/Organizations/Events/Create",
            DraftFields(),
            "/Organizations/Events/Create"
        );
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(created.Headers.Location!.OriginalString, Does.Contain("/Organizations/Manage"));

        int eventId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var draft = await db.Events.AsNoTracking().SingleAsync(e => e.Title == LifecycleEventTitle);
            Assert.That(draft.Status, Is.EqualTo(EventStatus.Draft));
            eventId = draft.EventId;
        }

        // 2. The draft stays hidden from public discovery.
        var anonymous = factory.CreateNoRedirectClient();
        Assert.That(await anonymous.GetStringAsync("/"), Does.Not.Contain(LifecycleEventTitle));
        Assert.That(
            (await anonymous.GetAsync($"/Events/Details/{eventId}")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound)
        );

        // 3. Organizer submits the draft for moderation.
        var submitted = await organizer.PostFormAsync(
            $"/Organizations/Events/Submit/{eventId}",
            new Dictionary<string, string>(),
            "/Organizations/Manage"
        );
        Assert.That(submitted.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await EventStatusAsync(factory, eventId), Is.EqualTo(EventStatus.PendingApproval));

        // 4. Administrator reviews the queue and returns the event with a reason.
        var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        Assert.That(await admin.GetStringAsync("/Admin"), Does.Contain("/Admin/Events/Pending"));
        Assert.That(await admin.GetStringAsync("/Admin/Events/Pending"), Does.Contain(LifecycleEventTitle));

        var returned = await admin.PostFormAsync(
            $"/Admin/Events/Return/{eventId}",
            new Dictionary<string, string> { ["reason"] = "Please describe the venue more clearly." },
            "/Admin/Events/Pending"
        );
        Assert.That(returned.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await EventStatusAsync(factory, eventId), Is.EqualTo(EventStatus.Rejected));

        // 5. Organizer edits the returned event and re-submits it.
        var edited = await organizer.PostFormAsync(
            $"/Organizations/Events/Edit/{eventId}",
            DraftFields(venue: "PUP Main Campus, CCIS Laboratory 3"),
            $"/Organizations/Events/Edit/{eventId}"
        );
        Assert.That(edited.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        var resubmitted = await organizer.PostFormAsync(
            $"/Organizations/Events/Submit/{eventId}",
            new Dictionary<string, string>(),
            "/Organizations/Manage"
        );
        Assert.That(resubmitted.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await EventStatusAsync(factory, eventId), Is.EqualTo(EventStatus.PendingApproval));

        // 6. Administrator approves the event.
        var approved = await admin.PostFormAsync(
            $"/Admin/Events/Approve/{eventId}",
            new Dictionary<string, string>(),
            "/Admin/Events/Pending"
        );
        Assert.That(approved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await EventStatusAsync(factory, eventId), Is.EqualTo(EventStatus.Approved));

        // 7. The approved event becomes publicly discoverable.
        var landingHtml = await anonymous.GetStringAsync("/");
        Assert.That(landingHtml, Does.Contain(LifecycleEventTitle));
        Assert.That(landingHtml, Does.Contain("campus-title"));
        Assert.That(landingHtml, Does.Contain("href=\"/Events\""));
        var detailsUrl = $"/Events/Details/{eventId}";
        var eventListingHtml = await anonymous.GetStringAsync("/Events");
        Assert.That(eventListingHtml, Does.Contain($"href=\"{detailsUrl}\""));
        Assert.That(eventListingHtml, Does.Not.Contain("campus-title"));
        Assert.That((await anonymous.GetAsync($"/Events/Details/{eventId}")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detailsHtml = await anonymous.GetStringAsync(detailsUrl);
        var returnQuery = $"?returnUrl={Uri.EscapeDataString(detailsUrl)}";
        Assert.That(detailsHtml, Does.Contain($"/Auth/Login{returnQuery}"));
        Assert.That(detailsHtml, Does.Contain($"/Auth/Register{returnQuery}"));
        Assert.That(
            await anonymous.GetStringAsync($"/Auth/Login{returnQuery}"),
            Does.Contain($"/Auth/Register{returnQuery}")
        );
        Assert.That(
            await anonymous.GetStringAsync($"/Auth/Register{returnQuery}"),
            Does.Contain($"/Auth/Login{returnQuery}")
        );

        // 8. Student registers from the event details page.
        var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var studentHomeRedirect = await student.GetAsync("/");
        Assert.That(studentHomeRedirect.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(studentHomeRedirect.Headers.Location!.OriginalString, Is.EqualTo("/Events"));
        Assert.That(await student.GetStringAsync("/Events"), Does.Contain("My registrations"));

        var beforeHtml = await student.GetStringAsync(detailsUrl);
        Assert.That(beforeHtml, Does.Contain("Register for this event"));
        Assert.That(beforeHtml, Does.Contain("5 of 5 seats left"));

        var registered = await student.PostFormAsync(
            "/Registrations/Create",
            new Dictionary<string, string> { ["eventId"] = eventId.ToString(CultureInfo.InvariantCulture) },
            detailsUrl
        );
        Assert.That(registered.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        // 9. Student sees the confirmed registration, decremented seats, and the list entry.
        var registeredHtml = await student.GetStringAsync(detailsUrl);
        Assert.That(registeredHtml, Does.Contain("Cancel registration"));
        Assert.That(registeredHtml, Does.Contain("4 of 5 seats left"));
        Assert.That(await student.GetStringAsync("/Registrations/Mine"), Does.Contain(LifecycleEventTitle));

        // 10. Organizer sees the participant and the same seat count.
        var participantsHtml = await organizer.GetStringAsync($"/Organizations/Events/Participants/{eventId}");
        Assert.That(participantsHtml, Does.Contain("Demo Student"));
        Assert.That(participantsHtml, Does.Contain("Remaining seats: 4"));

        // 11. Student cancels, so the details page offers registration again and seats are restored.
        var registrationId = await RegistrationIdAsync(factory, eventId);
        var cancelled = await student.PostFormAsync(
            $"/Registrations/Cancel/{registrationId}",
            new Dictionary<string, string>(),
            detailsUrl
        );
        Assert.That(cancelled.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        var cancelledHtml = await student.GetStringAsync(detailsUrl);
        Assert.That(cancelledHtml, Does.Contain("Register for this event"));
        Assert.That(cancelledHtml, Does.Contain("5 of 5 seats left"));
    }

    [Test]
    public async Task Milestone_two_moderation_bookmarks_schedule_and_attendance_flows_work_end_to_end()
    {
        using var factory = new CCIScoveryWebApplicationFactory();

        // 1. Admin dashboard exposes all three Milestone 2 management sections.
        var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var adminDashboardHtml = await admin.GetStringAsync("/Admin");
        Assert.That(adminDashboardHtml, Does.Contain("/Admin/Events/Pending"));
        Assert.That(adminDashboardHtml, Does.Contain("/Admin/Organizations"));
        Assert.That(adminDashboardHtml, Does.Contain("/Admin/Users"));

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
        Assert.That(verified.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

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
        Assert.That(promoted.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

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
        Assert.That(restored.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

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
        Assert.That(homeRedirect.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(homeRedirect.Headers.Location!.OriginalString, Is.EqualTo("/Events"));

        var homeHtml = await student.GetStringAsync("/Events");
        Assert.That(homeHtml, Does.Contain("/Schedule"));
        Assert.That(homeHtml, Does.Contain("/Bookmarks/Mine"));
        Assert.That(homeHtml, Does.Contain("/Registrations/Mine"));

        var bookmarked = await student.PostFormAsync(
            "/Bookmarks/Toggle",
            new Dictionary<string, string>
            {
                ["eventId"] = eventTwoId.ToString(CultureInfo.InvariantCulture),
                ["returnUrl"] = $"/Events/Details/{eventTwoId}",
            },
            $"/Events/Details/{eventTwoId}"
        );
        Assert.That(bookmarked.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await student.GetStringAsync("/Bookmarks/Mine"), Does.Contain("M2 Wired Overlapping Seminar"));

        var registered = await student.PostFormAsync(
            "/Registrations/Create",
            new Dictionary<string, string>
            {
                ["eventId"] = eventOneId.ToString(CultureInfo.InvariantCulture),
                ["returnUrl"] = $"/Events/Details/{eventOneId}",
            },
            $"/Events/Details/{eventOneId}"
        );
        Assert.That(registered.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        var scheduleHtml = await student.GetStringAsync("/Schedule");
        Assert.That(scheduleHtml, Does.Contain("M2 Wired Primary Workshop"));
        Assert.That(scheduleHtml, Does.Contain("M2 Wired Overlapping Seminar"));
        Assert.That(scheduleHtml, Does.Contain("Time conflict with:"));

        // 5. Student opens the QR attendance ticket linked from both Event Details and My Registrations.
        var registrationId = await RegistrationIdAsync(factory, eventOneId);
        var ticketUrl = $"/Attendance/Ticket/{registrationId}";
        Assert.That(await student.GetStringAsync($"/Events/Details/{eventOneId}"), Does.Contain(ticketUrl));
        Assert.That(await student.GetStringAsync("/Registrations/Mine"), Does.Contain(ticketUrl));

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
        Assert.That(ticketHtml, Does.Contain(checkInToken));
        Assert.That(ticketHtml, Does.Contain("/Registrations/Mine"));

        // 6. Organizer navigates from Manage and Participants to Scan, checks in the token, and verifies idempotency.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var evt = await db.Events.SingleAsync(e => e.EventId == eventOneId);
            var now = DateTime.UtcNow;
            evt.StartDateUtc = now.AddMinutes(30);
            evt.EndDateUtc = now.AddHours(3);
            await db.SaveChangesAsync();
        }

        var scanUrl = $"/Attendance/Scan/{eventOneId}";
        Assert.That(await organizer.GetStringAsync("/Organizations/Manage"), Does.Contain(scanUrl));
        Assert.That(
            await organizer.GetStringAsync($"/Organizations/Events/Participants/{eventOneId}"),
            Does.Contain(scanUrl)
        );

        var firstCheckIn = await organizer.PostFormAsync(
            "/Attendance/CheckIn",
            new Dictionary<string, string>
            {
                ["eventId"] = eventOneId.ToString(CultureInfo.InvariantCulture),
                ["token"] = checkInToken,
            },
            scanUrl
        );
        Assert.That(firstCheckIn.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var afterFirstScanHtml = await organizer.GetStringAsync(scanUrl);
        Assert.That(afterFirstScanHtml, Does.Contain("Attendance recorded."));
        Assert.That(afterFirstScanHtml, Does.Contain("Checked in: 1 of 1"));

        var participantsHtml = await organizer.GetStringAsync($"/Organizations/Events/Participants/{eventOneId}");
        Assert.That(participantsHtml, Does.Contain("Present"));

        var repeatCheckIn = await organizer.PostFormAsync(
            "/Attendance/CheckIn",
            new Dictionary<string, string>
            {
                ["eventId"] = eventOneId.ToString(CultureInfo.InvariantCulture),
                ["token"] = checkInToken,
            },
            scanUrl
        );
        Assert.That(repeatCheckIn.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await organizer.GetStringAsync(scanUrl), Does.Contain("already checked in"));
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
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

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
        Assert.That(submitted.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        var approved = await admin.PostFormAsync(
            $"/Admin/Events/Approve/{eventId}",
            new Dictionary<string, string>(),
            "/Admin/Events/Pending"
        );
        Assert.That(approved.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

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
