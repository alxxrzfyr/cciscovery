using System.Globalization;
using System.Net;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

public sealed class OrganizationsTests
{
    [Fact]
    public async Task Manage_requires_organization_role()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var anonymous = factory.CreateNoRedirectClient();
        var redirect = await anonymous.GetAsync("/Organizations/Manage");
        Assert.Contains("/Auth/Login", redirect.Headers.Location!.OriginalString);

        var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        redirect = await student.GetAsync("/Organizations/Manage");
        Assert.Contains("/Auth/AccessDenied", redirect.Headers.Location!.OriginalString);

        var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        redirect = await admin.GetAsync("/Organizations/Manage");
        Assert.Contains("/Auth/AccessDenied", redirect.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Organizer_can_create_draft_event()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        var expectedStartUtc = FutureUtcHour(10, 1);
        var response = await client.PostFormAsync(
            "/Organizations/Events/Create",
            ValidCreateFields(expectedStartUtc),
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
        Assert.Equal(expectedStartUtc, DateTime.SpecifyKind(evt.StartDateUtc, DateTimeKind.Utc));
    }

    [Fact]
    public async Task Create_rejects_invalid_input_and_unlinked_organizer()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var startUtc = FutureUtcHour(10, 1);
        var bad = ValidCreateFields(startUtc);
        bad["EndDateLocal"] = FormatLocalInput(startUtc);
        bad["RegistrationDeadlineLocal"] = FormatLocalInput(startUtc.AddDays(1));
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
            var draftStartUtc = FutureUtcHour(10, 1);
            var evt = new CCIScovery.Web.Models.Event
            {
                OrganizationId = org.OrganizationId,
                CreatedByUserId = creator.Id,
                Title = "Editable Draft",
                Description = "Long enough description for validation.",
                Category = EventCategory.Workshop,
                EventType = EventType.OnSite,
                StartDateUtc = draftStartUtc,
                EndDateUtc = draftStartUtc.AddHours(2),
                RegistrationDeadlineUtc = draftStartUtc.AddDays(-1),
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

    [Fact]
    public async Task Verified_organizer_can_submit_draft_event()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        var eventId = await AddDraftEventAsync(factory, "BE-C2 Submit Draft");
        var response = await client.PostFormAsync(
            $"/Organizations/Events/Submit/{eventId}",
            new Dictionary<string, string>(),
            "/Organizations/Profile"
        );

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Organizations/Manage", response.Headers.Location!.OriginalString);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var evt = await db.Events.SingleAsync(e => e.EventId == eventId);
        Assert.Equal(EventStatus.PendingApproval, evt.Status);
        Assert.NotNull(evt.UpdatedAtUtc);
    }

    [Fact]
    public async Task Unverified_organization_cannot_submit_draft_event()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var organization = await db.Organizations.SingleAsync(o => o.ShortCode == "AWSCC");
            organization.Status = OrganizationStatus.Pending;
            await db.SaveChangesAsync();
        }

        var eventId = await AddDraftEventAsync(factory, "BE-C2 Unverified Draft");
        var response = await client.PostFormAsync(
            $"/Organizations/Events/Submit/{eventId}",
            new Dictionary<string, string>(),
            "/Organizations/Profile"
        );

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Organizations/Manage", response.Headers.Location!.OriginalString);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var evt = await db.Events.SingleAsync(e => e.EventId == eventId);
            Assert.Equal(EventStatus.Draft, evt.Status);
        }

        var html = await client.GetStringAsync("/Organizations/Manage");
        Assert.Contains("Only events from verified organizations can be submitted.", html);
    }

    [Fact]
    public async Task Organizer_cannot_submit_or_view_participants_for_another_organization()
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

        var submit = await client.PostFormAsync(
            $"/Organizations/Events/Submit/{otherEventId}",
            new Dictionary<string, string>(),
            "/Organizations/Profile"
        );
        Assert.Equal(HttpStatusCode.NotFound, submit.StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await client.GetAsync($"/Organizations/Events/Participants/{otherEventId}")).StatusCode
        );

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var evt = await db.Events.SingleAsync(e => e.EventId == otherEventId);
            Assert.Equal(EventStatus.PendingApproval, evt.Status);
        }
    }

    [Fact]
    public async Task Participants_view_lists_confirmed_registrants_and_remaining_seats()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        int eventId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var evt = await db.Events.SingleAsync(e => e.Title == "AWS Cloud Practitioner Study Jam");
            var admin = await db.Users.SingleAsync(u => u.Email == DemoDataSeeder.AdminEmail);
            db.Registrations.Add(
                new Registration
                {
                    UserId = admin.Id,
                    EventId = evt.EventId,
                    Status = RegistrationStatus.Confirmed,
                    CheckInToken = "BE-C2-Admin-Registration-Token",
                }
            );
            await db.SaveChangesAsync();
            eventId = evt.EventId;
        }

        var response = await client.GetAsync($"/Organizations/Events/Participants/{eventId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("AWS Cloud Practitioner Study Jam", html);
        Assert.Contains("Demo Student", html);
        Assert.Contains("Demo Administrator", html);
        Assert.Contains("Remaining seats: 38", html);
    }

    [Fact]
    public async Task Organizer_can_update_profile_without_changing_status_or_targeting_another_organization()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        int otherOrganizationId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            otherOrganizationId = await db
                .Organizations.Where(o => o.ShortCode == "GDG")
                .Select(o => o.OrganizationId)
                .SingleAsync();
        }

        var fields = new Dictionary<string, string>
        {
            ["OrganizationId"] = otherOrganizationId.ToString(CultureInfo.InvariantCulture),
            ["Name"] = "AWS Cloud Club Updated",
            ["ShortCode"] = "awscc",
            ["Description"] = "Updated description for the AWS Cloud Club organization profile.",
            ["ContactEmail"] = "org.awscc@example.com",
            ["Status"] = nameof(OrganizationStatus.Suspended),
        };

        var response = await client.PostFormAsync("/Organizations/Profile", fields, "/Organizations/Profile");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Organizations/Profile", response.Headers.Location!.OriginalString);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var organization = await db.Organizations.SingleAsync(o => o.ShortCode == "AWSCC");
            Assert.Equal("AWS Cloud Club Updated", organization.Name);
            Assert.Equal(OrganizationStatus.Verified, organization.Status);
            Assert.Equal("org.awscc@example.com", organization.ContactEmail);

            var otherOrganization = await db.Organizations.SingleAsync(o => o.OrganizationId == otherOrganizationId);
            Assert.Equal("Google Developer Group", otherOrganization.Name);
        }

        var html = await client.GetStringAsync("/Organizations/Profile");
        Assert.Contains("AWS Cloud Club Updated", html);
        Assert.Contains("Status: Verified", html);
    }

    [Fact]
    public async Task Administrator_is_denied_organization_workspace_profile_and_participants()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);

        int eventId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            eventId = await db
                .Events.Where(e => e.Title == DemoDataSeeder.PendingEventTitle)
                .Select(e => e.EventId)
                .SingleAsync();
        }

        foreach (
            var path in new[]
            {
                "/Organizations/Manage",
                "/Organizations/Profile",
                "/Organizations/Events/Create",
                $"/Organizations/Events/Participants/{eventId}",
            }
        )
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Contains("/Auth/AccessDenied", response.Headers.Location!.OriginalString);
        }
    }

    [Fact]
    public async Task Create_rejects_extreme_early_and_already_ended_dates_with_validation_view()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        var early = ValidCreateFields();
        early["Title"] = "Extreme Early Date Event";
        early["StartDateLocal"] = "0001-01-01T00:00";
        early["EndDateLocal"] = "0001-01-01T01:00";
        early["RegistrationDeadlineLocal"] = "0001-01-01T00:00";

        using var earlyResponse = await client.PostFormAsync(
            "/Organizations/Events/Create",
            early,
            "/Organizations/Events/Create"
        );
        Assert.Equal(HttpStatusCode.OK, earlyResponse.StatusCode);
        var earlyHtml = await earlyResponse.Content.ReadAsStringAsync();
        Assert.Contains("Enter a valid start date and time.", earlyHtml);

        var pastStartUtc = FutureUtcHour(-2, 1);
        var past = ValidCreateFields();
        past["Title"] = "Already Ended Past Event";
        past["StartDateLocal"] = FormatLocalInput(pastStartUtc);
        past["EndDateLocal"] = FormatLocalInput(pastStartUtc.AddHours(2));
        past["RegistrationDeadlineLocal"] = FormatLocalInput(pastStartUtc.AddHours(-1));

        using var pastResponse = await client.PostFormAsync(
            "/Organizations/Events/Create",
            past,
            "/Organizations/Events/Create"
        );
        Assert.Equal(HttpStatusCode.OK, pastResponse.StatusCode);
        var pastHtml = await pastResponse.Content.ReadAsStringAsync();
        Assert.Contains("Event end date must be in the future.", pastHtml);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(
            await db.Events.AnyAsync(e =>
                e.Title == "Extreme Early Date Event" || e.Title == "Already Ended Past Event"
            )
        );
    }

    [Fact]
    public async Task Create_surfaces_venue_map_url_error_even_when_registration_deadline_is_missing()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        var fields = ValidCreateFields();
        fields["Title"] = "Missing Deadline Invalid Map Event";
        fields["RegistrationDeadlineLocal"] = string.Empty;
        fields["VenueMapUrl"] = "http://insecure.example";

        using var response = await client.PostFormAsync(
            "/Organizations/Events/Create",
            fields,
            "/Organizations/Events/Create"
        );
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Venue map URL must be a valid https:// URL.", html);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Events.AnyAsync(e => e.Title == "Missing Deadline Invalid Map Event"));
    }

    [Fact]
    public async Task Participants_view_omits_attendance_scan_link_for_draft_event()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        var draftEventId = await AddDraftEventAsync(factory, "Draft Event Without Scan Link");
        using var response = await client.GetAsync($"/Organizations/Events/Participants/{draftEventId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Draft Event Without Scan Link", html);
        Assert.DoesNotContain("/Attendance/Scan/", html);
    }

    [Fact]
    public async Task Suspended_organization_cannot_open_create_event_and_sees_suspended_message()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var organization = await db.Organizations.SingleAsync(o => o.ShortCode == "AWSCC");
            organization.Status = OrganizationStatus.Suspended;
            await db.SaveChangesAsync();
        }

        using var response = await client.GetAsync("/Organizations/Events/Create");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Organizations/Manage", response.Headers.Location!.OriginalString);

        var html = await client.GetStringAsync("/Organizations/Manage");
        Assert.Contains("Your organization is suspended and cannot manage events.", html);
        Assert.DoesNotContain("not linked", html, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<int> AddDraftEventAsync(
        CCIScoveryWebApplicationFactory factory,
        string title,
        string organizationShortCode = "AWSCC"
    )
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var organization = await db.Organizations.SingleAsync(o => o.ShortCode == organizationShortCode);
        var creator = await db.Users.SingleAsync(u => u.Email == DemoDataSeeder.OrganizerEmail);
        var startUtc = FutureUtcHour(10, 1);
        var evt = new Event
        {
            OrganizationId = organization.OrganizationId,
            CreatedByUserId = creator.Id,
            Title = title,
            Description = "Long enough description for a BE-C2 draft event.",
            Category = EventCategory.Workshop,
            EventType = EventType.OnSite,
            StartDateUtc = startUtc,
            EndDateUtc = startUtc.AddHours(2),
            RegistrationDeadlineUtc = startUtc.AddDays(-1),
            Venue = "Lab 1",
            Capacity = 20,
            Status = EventStatus.Draft,
        };
        db.Events.Add(evt);
        await db.SaveChangesAsync();
        return evt.EventId;
    }

    private static DateTime FutureUtcHour(int daysFromNow, int utcHour = 1)
    {
        var date = DateTime.UtcNow.Date.AddDays(daysFromNow);
        return new DateTime(date.Year, date.Month, date.Day, utcHour, 0, 0, DateTimeKind.Utc);
    }

    private static string FormatLocalInput(DateTime utc) =>
        PhilippineTime.ToLocal(utc).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);

    private static Dictionary<string, string> ValidCreateFields(DateTime? startUtc = null)
    {
        var start = startUtc ?? FutureUtcHour(10, 1);
        return new Dictionary<string, string>
        {
            ["Title"] = "BE-C1 Draft Event",
            ["Description"] = "This is a sufficiently long description for the draft event.",
            ["Category"] = nameof(EventCategory.Workshop),
            ["EventType"] = nameof(EventType.OnSite),
            ["StartDateLocal"] = FormatLocalInput(start),
            ["EndDateLocal"] = FormatLocalInput(start.AddHours(2)),
            ["RegistrationDeadlineLocal"] = FormatLocalInput(start.AddHours(-16)),
            ["Venue"] = "PUP CCIS Lab 1",
            ["VenueMapUrl"] = "https://maps.example.com/venue",
            ["Capacity"] = "45",
        };
    }
}
