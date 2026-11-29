using System.Net;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

public sealed class OrganizationsTests
{
    [Fact]
    public async Task Manage_requires_organizer_or_admin()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var anonymous = factory.CreateNoRedirectClient();
        var redirect = await anonymous.GetAsync("/Organizations/Manage");
        Assert.Contains("/Auth/Login", redirect.Headers.Location!.OriginalString);

        var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        redirect = await student.GetAsync("/Organizations/Manage");
        Assert.Contains("/Auth/AccessDenied", redirect.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Organizer_can_create_draft_event()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        var response = await client.PostFormAsync(
            "/Organizations/Events/Create",
            ValidCreateFields(),
            "/Organizations/Events/Create"
        );
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Organizations/Manage", response.Headers.Location!.OriginalString);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var evt = await db.Events.SingleAsync(e => e.Title == "BE-C1 Draft Event");
        var awscc = await db.Organizations.SingleAsync(o => o.ShortCode == "AWSCC");
        Assert.Equal(EventStatus.Draft, evt.Status);
        Assert.Equal(awscc.OrganizationId, evt.OrganizationId);
        Assert.Equal(45, evt.Capacity);
        Assert.Equal("https://maps.example.com/venue", evt.VenueMapUrl);
        Assert.Equal(
            new DateTime(2026, 12, 10, 1, 0, 0, DateTimeKind.Utc),
            DateTime.SpecifyKind(evt.StartDateUtc, DateTimeKind.Utc)
        );
    }

    [Fact]
    public async Task Create_rejects_invalid_input_and_unlinked_organizer()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var bad = ValidCreateFields();
        bad["EndDateLocal"] = "2026-12-10T09:00";
        bad["RegistrationDeadlineLocal"] = "2026-12-11T09:00";
        bad["Capacity"] = "0";
        bad["VenueMapUrl"] = "http://insecure.example.com/map";

        var response = await client.PostFormAsync("/Organizations/Events/Create", bad, "/Organizations/Events/Create");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("End date must be after start date.", html);
        Assert.Contains("Registration deadline must be on or before the start date.", html);
        Assert.Contains("Venue map URL must be a valid https:// URL.", html);

        using (var isolated = new CCIScoveryWebApplicationFactory())
        {
            var isolatedClient = isolated.CreateNoRedirectClient();
            await isolatedClient.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
            var token = await isolatedClient.GetAntiforgeryTokenAsync("/Organizations/Events/Create");
            using (var scope = isolated.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var organizer = await db.Users.SingleAsync(u => u.Email == DemoDataSeeder.OrganizerEmail);
                organizer.OrganizationId = null;
                await db.SaveChangesAsync();
            }

            var fields = ValidCreateFields();
            fields["__RequestVerificationToken"] = token;
            var blocked = await isolatedClient.PostAsync(
                "/Organizations/Events/Create",
                new FormUrlEncodedContent(fields)
            );
            Assert.Equal(HttpStatusCode.Redirect, blocked.StatusCode);
            Assert.Contains("/Organizations/Manage", blocked.Headers.Location!.OriginalString);
        }
    }

    [Fact]
    public async Task Organizer_can_edit_own_draft_or_rejected_event_only()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        int eventId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var org = await db.Organizations.SingleAsync(o => o.ShortCode == "AWSCC");
            var creator = await db.Users.SingleAsync(u => u.Email == DemoDataSeeder.OrganizerEmail);
            var evt = new CCIScovery.Web.Models.Event
            {
                OrganizationId = org.OrganizationId,
                CreatedByUserId = creator.Id,
                Title = "Editable Draft",
                Description = "Long enough description for validation.",
                Category = EventCategory.Workshop,
                EventType = EventType.OnSite,
                StartDateUtc = new DateTime(2026, 12, 10, 1, 0, 0, DateTimeKind.Utc),
                EndDateUtc = new DateTime(2026, 12, 10, 3, 0, 0, DateTimeKind.Utc),
                RegistrationDeadlineUtc = new DateTime(2026, 12, 9, 1, 0, 0, DateTimeKind.Utc),
                Venue = "Lab 1",
                Capacity = 20,
                Status = EventStatus.Draft,
            };
            db.Events.Add(evt);
            await db.SaveChangesAsync();
            eventId = evt.EventId;
        }

        var editFields = ValidCreateFields();
        editFields["Title"] = "Edited Draft Title";
        editFields["Capacity"] = "55";
        var response = await client.PostFormAsync(
            $"/Organizations/Events/Edit/{eventId}",
            editFields,
            $"/Organizations/Events/Edit/{eventId}"
        );
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var evt = await db.Events.SingleAsync(e => e.EventId == eventId);
            Assert.Equal("Edited Draft Title", evt.Title);
            Assert.Equal(55, evt.Capacity);
            Assert.Equal(EventStatus.Draft, evt.Status);

            evt.Status = EventStatus.PendingApproval;
            await db.SaveChangesAsync();
        }

        var blockedEdit = await client.GetAsync($"/Organizations/Events/Edit/{eventId}");
        Assert.Equal(HttpStatusCode.NotFound, blockedEdit.StatusCode);
    }

    [Fact]
    public async Task Organizer_cannot_edit_another_org_event_and_post_requires_antiforgery()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        int otherEventId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            otherEventId = await db
                .Events.Where(e => e.Title == DemoDataSeeder.PendingEventTitle)
                .Select(e => e.EventId)
                .SingleAsync();
        }

        Assert.Equal(
            HttpStatusCode.NotFound,
            (await client.GetAsync($"/Organizations/Events/Edit/{otherEventId}")).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostFormAsync("/Organizations/Events/Create", ValidCreateFields())).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await client.PostFormAsync($"/Organizations/Events/Edit/{otherEventId}", ValidCreateFields())).StatusCode
        );
    }

    private static Dictionary<string, string> ValidCreateFields() =>
        new()
        {
            ["Title"] = "BE-C1 Draft Event",
            ["Description"] = "This is a sufficiently long description for the draft event.",
            ["Category"] = nameof(EventCategory.Workshop),
            ["EventType"] = nameof(EventType.OnSite),
            ["StartDateLocal"] = "2026-12-10T09:00",
            ["EndDateLocal"] = "2026-12-10T11:00",
            ["RegistrationDeadlineLocal"] = "2026-12-09T17:00",
            ["Venue"] = "PUP CCIS Lab 1",
            ["VenueMapUrl"] = "https://maps.example.com/venue",
            ["Capacity"] = "45",
        };
}
