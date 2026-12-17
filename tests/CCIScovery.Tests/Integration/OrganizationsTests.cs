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

[TestFixture]
public sealed class OrganizationsTests
{
    [Test]
    public async Task Manage_requires_organization_role()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var anonymous = factory.CreateNoRedirectClient();
        var redirect = await anonymous.GetAsync("/Organizations/Manage");
        Assert.That(redirect.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));

        var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        redirect = await student.GetAsync("/Organizations/Manage");
        Assert.That(redirect.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        redirect = await admin.GetAsync("/Organizations/Manage");
        Assert.That(redirect.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));
    }

    [Test]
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
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Does.Contain("/Organizations/Manage"));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var evt = await db.Events.SingleAsync(e => e.Title == "BE-C1 Draft Event");
        var awscc = await db.Organizations.SingleAsync(o => o.ShortCode == "AWSCC");
        Assert.That(evt.Status, Is.EqualTo(EventStatus.Draft));
        Assert.That(evt.OrganizationId, Is.EqualTo(awscc.OrganizationId));
        Assert.That(evt.Capacity, Is.EqualTo(45));
        Assert.That(evt.VenueMapUrl, Is.EqualTo("https://maps.example.com/venue"));
        Assert.That(DateTime.SpecifyKind(evt.StartDateUtc, DateTimeKind.Utc), Is.EqualTo(expectedStartUtc));
    }

    [Test]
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
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("End date must be after start date."));
        Assert.That(html, Does.Contain("Registration deadline must be on or before the start date."));
        Assert.That(html, Does.Contain("Venue map URL must be a valid https:// URL."));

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
            Assert.That(blocked.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(blocked.Headers.Location!.OriginalString, Does.Contain("/Organizations/Manage"));
        }
    }

    [Test]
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
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var evt = await db.Events.SingleAsync(e => e.EventId == eventId);
            Assert.That(evt.Title, Is.EqualTo("Edited Draft Title"));
            Assert.That(evt.Capacity, Is.EqualTo(55));
            Assert.That(evt.Status, Is.EqualTo(EventStatus.Draft));

            evt.Status = EventStatus.PendingApproval;
            await db.SaveChangesAsync();
        }

        var blockedEdit = await client.GetAsync($"/Organizations/Events/Edit/{eventId}");
        Assert.That(blockedEdit.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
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

        Assert.That(
            (await client.GetAsync($"/Organizations/Events/Edit/{otherEventId}")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound)
        );
        Assert.That(
            (await client.PostFormAsync("/Organizations/Events/Create", ValidCreateFields())).StatusCode,
            Is.EqualTo(HttpStatusCode.BadRequest)
        );
        Assert.That(
            (await client.PostFormAsync($"/Organizations/Events/Edit/{otherEventId}", ValidCreateFields())).StatusCode,
            Is.EqualTo(HttpStatusCode.BadRequest)
        );
    }

    [Test]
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

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Does.Contain("/Organizations/Manage"));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var evt = await db.Events.SingleAsync(e => e.EventId == eventId);
        Assert.That(evt.Status, Is.EqualTo(EventStatus.PendingApproval));
        Assert.That(evt.UpdatedAtUtc, Is.Not.Null);
    }

    [Test]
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

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Does.Contain("/Organizations/Manage"));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var evt = await db.Events.SingleAsync(e => e.EventId == eventId);
            Assert.That(evt.Status, Is.EqualTo(EventStatus.Draft));
        }

        var html = await client.GetStringAsync("/Organizations/Manage");
        Assert.That(html, Does.Contain("Only events from verified organizations can be submitted."));
    }

    [Test]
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
        Assert.That(submit.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(
            (await client.GetAsync($"/Organizations/Events/Participants/{otherEventId}")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound)
        );

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var evt = await db.Events.SingleAsync(e => e.EventId == otherEventId);
            Assert.That(evt.Status, Is.EqualTo(EventStatus.PendingApproval));
        }
    }

    [Test]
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
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("AWS Cloud Practitioner Study Jam"));
        Assert.That(html, Does.Contain("Demo Student"));
        Assert.That(html, Does.Contain("Demo Administrator"));
        Assert.That(html, Does.Contain("Remaining seats: 38"));
    }

    [Test]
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
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Does.Contain("/Organizations/Profile"));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var organization = await db.Organizations.SingleAsync(o => o.ShortCode == "AWSCC");
            Assert.That(organization.Name, Is.EqualTo("AWS Cloud Club Updated"));
            Assert.That(organization.Status, Is.EqualTo(OrganizationStatus.Verified));
            Assert.That(organization.ContactEmail, Is.EqualTo("org.awscc@example.com"));

            var otherOrganization = await db.Organizations.SingleAsync(o => o.OrganizationId == otherOrganizationId);
            Assert.That(otherOrganization.Name, Is.EqualTo("Google Developer Group"));
        }

        var html = await client.GetStringAsync("/Organizations/Profile");
        Assert.That(html, Does.Contain("AWS Cloud Club Updated"));
        Assert.That(html, Does.Contain("Status: Verified"));
    }

    [Test]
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
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(response.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));
        }
    }

    [Test]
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
        Assert.That(earlyResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var earlyHtml = await earlyResponse.Content.ReadAsStringAsync();
        Assert.That(earlyHtml, Does.Contain("Enter a valid start date and time."));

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
        Assert.That(pastResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var pastHtml = await pastResponse.Content.ReadAsStringAsync();
        Assert.That(pastHtml, Does.Contain("Event end date must be in the future."));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.That(
            await db.Events.AnyAsync(e =>
                e.Title == "Extreme Early Date Event" || e.Title == "Already Ended Past Event"
            ),
            Is.False
        );
    }

    [Test]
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
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("Venue map URL must be a valid https:// URL."));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.That(await db.Events.AnyAsync(e => e.Title == "Missing Deadline Invalid Map Event"), Is.False);
    }

    [Test]
    public async Task Participants_view_omits_attendance_scan_link_for_draft_event()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        var draftEventId = await AddDraftEventAsync(factory, "Draft Event Without Scan Link");
        using var response = await client.GetAsync($"/Organizations/Events/Participants/{draftEventId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("Draft Event Without Scan Link"));
        Assert.That(html, Does.Not.Contain("/Attendance/Scan/"));
    }

    [Test]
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
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Does.Contain("/Organizations/Manage"));

        var html = await client.GetStringAsync("/Organizations/Manage");
        Assert.That(html, Does.Contain("Your organization is suspended and cannot manage events."));
        Assert.That(html, Does.Not.Contain("not linked").IgnoreCase);
    }

    [Test]
    public async Task Organizer_sees_return_reason_across_revisions_and_fresh_login_and_clears_on_approval()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var organizer = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        var eventId = await AddDraftEventAsync(factory, "Returned Feedback Event");
        using (
            var submit1 = await organizer.PostFormAsync(
                $"/Organizations/Events/Submit/{eventId}",
                new Dictionary<string, string>(),
                "/Organizations/Manage"
            )
        )
        {
            Assert.That(submit1.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);

        const string reason1 = "First revision feedback: clarify the room number.";
        using (
            var ret1 = await admin.PostFormAsync(
                $"/Admin/Events/Return/{eventId}",
                new Dictionary<string, string> { ["reason"] = reason1 },
                "/Admin/Events/Pending"
            )
        )
        {
            Assert.That(ret1.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        // Fresh sign-in as organizer -> reason1 is visible on Manage, EditEvent, and /live/notifications.
        var freshOrg = factory.CreateNoRedirectClient();
        await freshOrg.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        Assert.That(await freshOrg.GetStringAsync("/Organizations/Manage"), Does.Contain(reason1));
        Assert.That(await freshOrg.GetStringAsync($"/Organizations/Events/Edit/{eventId}"), Does.Contain(reason1));
        Assert.That(await freshOrg.GetStringAsync("/live/notifications"), Does.Contain(reason1));

        // Edit & resubmit -> ReturnReason clears while PendingApproval, then Admin returns with reason2.
        using (
            var edit = await freshOrg.PostFormAsync(
                $"/Organizations/Events/Edit/{eventId}",
                ValidCreateFields(),
                $"/Organizations/Events/Edit/{eventId}"
            )
        )
        {
            Assert.That(edit.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        using (
            var submit2 = await freshOrg.PostFormAsync(
                $"/Organizations/Events/Submit/{eventId}",
                new Dictionary<string, string>(),
                "/Organizations/Manage"
            )
        )
        {
            Assert.That(submit2.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        const string reason2 = "Second revision feedback: update the registration deadline.";
        using (
            var ret2 = await admin.PostFormAsync(
                $"/Admin/Events/Return/{eventId}",
                new Dictionary<string, string> { ["reason"] = reason2 },
                "/Admin/Events/Pending"
            )
        )
        {
            Assert.That(ret2.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }

        var editHtml2 = await freshOrg.GetStringAsync($"/Organizations/Events/Edit/{eventId}");
        Assert.That(editHtml2, Does.Contain(reason2));
        Assert.That(editHtml2, Does.Not.Contain(reason1));

        // Resubmit & approve -> ReturnReason is cleared in DB.
        await freshOrg.PostFormAsync(
            $"/Organizations/Events/Submit/{eventId}",
            new Dictionary<string, string>(),
            "/Organizations/Manage"
        );
        await admin.PostFormAsync(
            $"/Admin/Events/Approve/{eventId}",
            new Dictionary<string, string>(),
            "/Admin/Events/Pending"
        );

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var finalEvt = await db.Events.AsNoTracking().SingleAsync(e => e.EventId == eventId);
        Assert.That(finalEvt.Status, Is.EqualTo(EventStatus.Approved));
        Assert.That(finalEvt.ReturnReason, Is.Null);
    }

    [Test]
    public async Task Organizer_can_delete_own_draft_and_rejected_events_only()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var organizer = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        var draftId = await AddDraftEventAsync(factory, "Deletable Draft Event");
        var rejectedId = await AddDraftEventAsync(factory, "Deletable Rejected Event");
        var pendingId = await AddDraftEventAsync(factory, "Non-Deletable Pending Event");
        int otherOrgEventId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.Events.SingleAsync(e => e.EventId == rejectedId)).Status = EventStatus.Rejected;
            (await db.Events.SingleAsync(e => e.EventId == pendingId)).Status = EventStatus.PendingApproval;
            await db.SaveChangesAsync();

            otherOrgEventId = await db
                .Events.Where(e => e.Title == DemoDataSeeder.PendingEventTitle)
                .Select(e => e.EventId)
                .SingleAsync();
        }

        // Antiforgery required.
        Assert.That(
            (
                await organizer.PostFormAsync(
                    $"/Organizations/Events/Delete/{draftId}",
                    new Dictionary<string, string>()
                )
            ).StatusCode,
            Is.EqualTo(HttpStatusCode.BadRequest)
        );

        // Delete draft & rejected succeeds.
        using var delDraft = await organizer.PostFormAsync(
            $"/Organizations/Events/Delete/{draftId}",
            new Dictionary<string, string>(),
            "/Organizations/Manage"
        );
        Assert.That(delDraft.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        using var delRejected = await organizer.PostFormAsync(
            $"/Organizations/Events/Delete/{rejectedId}",
            new Dictionary<string, string>(),
            "/Organizations/Manage"
        );
        Assert.That(delRejected.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        // Cannot delete PendingApproval or another org's event.
        using var delPending = await organizer.PostFormAsync(
            $"/Organizations/Events/Delete/{pendingId}",
            new Dictionary<string, string>(),
            "/Organizations/Manage"
        );
        Assert.That(delPending.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(
            await organizer.GetStringAsync("/Organizations/Manage"),
            Does.Contain("Only draft or returned events can be deleted.")
        );

        using var delOther = await organizer.PostFormAsync(
            $"/Organizations/Events/Delete/{otherOrgEventId}",
            new Dictionary<string, string>(),
            "/Organizations/Manage"
        );
        Assert.That(delOther.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        using var scopeCheck = factory.Services.CreateScope();
        var dbCheck = scopeCheck.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.That(await dbCheck.Events.AnyAsync(e => e.EventId == draftId), Is.False);
        Assert.That(await dbCheck.Events.AnyAsync(e => e.EventId == rejectedId), Is.False);
        Assert.That(await dbCheck.Events.AnyAsync(e => e.EventId == pendingId), Is.True);
        Assert.That(await dbCheck.Events.AnyAsync(e => e.EventId == otherOrgEventId), Is.True);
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
