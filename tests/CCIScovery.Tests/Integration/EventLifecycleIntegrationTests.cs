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
        Assert.Contains(LifecycleEventTitle, await anonymous.GetStringAsync("/"));
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/Events/Details/{eventId}")).StatusCode);

        // 8. Student registers from the event details page.
        var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        Assert.Contains("My registrations", await student.GetStringAsync("/"));

        var detailsUrl = $"/Events/Details/{eventId}";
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
