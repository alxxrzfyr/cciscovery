using System.Net;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

[TestFixture]
public sealed class RegistrationsTests : IDisposable
{
    private CCIScoveryWebApplicationFactory _factory = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp() => _factory = new CCIScoveryWebApplicationFactory();

    [OneTimeTearDown]
    public void OneTimeTearDown() => Dispose();

    public void Dispose()
    {
        if (_factory is not null)
        {
            _factory.Dispose();
            _factory = null!;
        }
    }

    [Test]
    public async Task Mine_requires_a_student_and_shows_only_their_approved_event_registrations()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        var anonymous = isolated.CreateNoRedirectClient();
        var redirect = await anonymous.GetAsync("/Registrations/Mine");
        Assert.That(redirect.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));

        var organizer = isolated.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        redirect = await organizer.GetAsync("/Registrations/Mine");
        Assert.That(redirect.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        var student = isolated.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var userId = await db
                .Users.Where(u => u.Email == DemoDataSeeder.StudentEmail)
                .Select(u => u.Id)
                .SingleAsync();
            var pendingId = await db
                .Events.Where(e => e.Title == DemoDataSeeder.PendingEventTitle)
                .Select(e => e.EventId)
                .SingleAsync();
            db.Registrations.Add(
                new Registration
                {
                    EventId = pendingId,
                    UserId = userId,
                    CheckInToken = System.Security.Cryptography.RandomNumberGenerator.GetHexString(32),
                }
            );
            await db.SaveChangesAsync();
        }
        var response = await student.GetAsync("/Registrations/Mine");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("AWS Cloud Practitioner Study Jam"));
        Assert.That(html, Does.Contain("Cancel registration"));
        Assert.That(html, Does.Contain("__RequestVerificationToken"));
        Assert.That(html, Does.Not.Contain(DemoDataSeeder.PendingEventTitle));

        var emptyStudent = isolated.CreateNoRedirectClient();
        await emptyStudent.PostFormAsync(
            "/Auth/Register",
            new Dictionary<string, string>
            {
                ["FullName"] = "Another Student",
                ["Email"] = "another.student@example.test",
                ["Password"] = "Valid@Pass1",
                ["ConfirmPassword"] = "Valid@Pass1",
                ["AcceptTerms"] = "true",
            },
            "/Auth/Register"
        );
        var emptyHtml = await emptyStudent.GetStringAsync("/Registrations/Mine");
        Assert.That(emptyHtml, Does.Contain("You have no registrations."));
        Assert.That(emptyHtml, Does.Not.Contain("AWS Cloud Practitioner Study Jam"));
    }

    [Test]
    public async Task Mine_paginates_all_approved_registrations()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        var client = isolated.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var userId = await db
                .Users.Where(u => u.Email == DemoDataSeeder.StudentEmail)
                .Select(u => u.Id)
                .SingleAsync();
            var sample = await db.Events.AsNoTracking().FirstAsync(e => e.Status == EventStatus.Approved);
            for (var i = 0; i < 11; i++)
            {
                var evt = new Event
                {
                    OrganizationId = sample.OrganizationId,
                    CreatedByUserId = sample.CreatedByUserId,
                    Title = $"Pagination event {i:D2}",
                    Description = sample.Description,
                    Category = sample.Category,
                    EventType = sample.EventType,
                    StartDateUtc = sample.StartDateUtc.AddDays(100 + i),
                    EndDateUtc = sample.EndDateUtc.AddDays(100 + i),
                    RegistrationDeadlineUtc = sample.RegistrationDeadlineUtc.AddDays(100 + i),
                    Venue = sample.Venue,
                    Capacity = 10,
                    Status = EventStatus.Approved,
                };
                db.Registrations.Add(
                    new Registration
                    {
                        Event = evt,
                        UserId = userId,
                        CheckInToken = System.Security.Cryptography.RandomNumberGenerator.GetHexString(32),
                    }
                );
            }
            await db.SaveChangesAsync();
        }

        var first = await client.GetStringAsync("/Registrations/Mine");
        Assert.That(first, Does.Contain("Page 1 of 2"));
        Assert.That(first, Does.Contain("Next"));
        Assert.That(first, Does.Not.Contain("Pagination event 10"));
        var second = await client.GetStringAsync("/Registrations/Mine?page=2");
        Assert.That(second, Does.Contain("Page 2 of 2"));
        Assert.That(second, Does.Contain("Previous"));
        Assert.That(second, Does.Contain("Pagination event 10"));
    }

    [Test]
    public async Task Details_status_is_scoped_to_the_signed_in_student_and_excludes_cancelled_registrations()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        int eventId;
        int registrationId;
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var userId = await db
                .Users.Where(u => u.Email == DemoDataSeeder.StudentEmail)
                .Select(u => u.Id)
                .SingleAsync();
            var registration = await db
                .Registrations.AsNoTracking()
                .Where(r => r.UserId == userId && r.Event.Title == "AWS Cloud Practitioner Study Jam")
                .Select(r => new { r.RegistrationId, r.EventId })
                .SingleAsync();
            registrationId = registration.RegistrationId;
            eventId = registration.EventId;
        }

        var detailsUrl = $"/Events/Details/{eventId}";

        var student = isolated.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var registeredHtml = await student.GetStringAsync(detailsUrl);
        Assert.That(registeredHtml, Does.Contain("Cancel registration"));
        Assert.That(registeredHtml, Does.Contain($"/Registrations/Cancel/{registrationId}"));
        Assert.That(registeredHtml, Does.Not.Contain("Register for this event"));

        var cancelled = await student.PostFormAsync(
            $"/Registrations/Cancel/{registrationId}",
            new Dictionary<string, string>(),
            detailsUrl
        );
        Assert.That(cancelled.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        var afterCancelHtml = await student.GetStringAsync(detailsUrl);
        Assert.That(afterCancelHtml, Does.Contain("Register for this event"));
        Assert.That(afterCancelHtml, Does.Contain("/Registrations/Create"));
        Assert.That(afterCancelHtml, Does.Not.Contain("Cancel registration"));

        var organizer = isolated.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var organizerDetails = await organizer.GetAsync(detailsUrl);
        Assert.That(organizerDetails.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(organizerDetails.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        var anonymousHtml = await isolated.CreateNoRedirectClient().GetStringAsync(detailsUrl);
        Assert.That(anonymousHtml, Does.Contain("Sign in to register"));
    }

    [Test]
    public async Task Details_hides_cancel_button_and_shows_checked_in_after_attendance_is_recorded()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        int eventId;
        int registrationId;
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var userId = await db
                .Users.Where(u => u.Email == DemoDataSeeder.StudentEmail)
                .Select(u => u.Id)
                .SingleAsync();
            var registration = await db.Registrations.SingleAsync(r =>
                r.UserId == userId && r.Event.Title == "AWS Cloud Practitioner Study Jam"
            );
            registration.AttendanceStatus = AttendanceStatus.Present;
            registration.CheckedInAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync();
            registrationId = registration.RegistrationId;
            eventId = registration.EventId;
        }

        using var student = isolated.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        using var response = await student.GetAsync($"/Events/Details/{eventId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("Checked in"));
        Assert.That(html, Does.Not.Contain("Cancel registration"));
        Assert.That(html, Does.Not.Contain($"/Registrations/Cancel/{registrationId}"));
    }

    [Test]
    public async Task Full_and_expired_events_are_rejected_and_external_return_urls_are_not_followed()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        var client = isolated.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        int fullId;
        int expiredId;
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            fullId = await db
                .Events.Where(e => e.Title == DemoDataSeeder.FullEventTitle)
                .Select(e => e.EventId)
                .SingleAsync();
            var evt = await db.Events.SingleAsync(e => e.Title == "Web Security Tech Talk");
            evt.RegistrationDeadlineUtc = DateTime.UtcNow.AddDays(-1);
            expiredId = evt.EventId;
            await db.SaveChangesAsync();
        }

        foreach (var eventId in new[] { fullId, expiredId })
        {
            var response = await client.PostFormAsync(
                "/Registrations/Create",
                new Dictionary<string, string>
                {
                    ["eventId"] = eventId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["returnUrl"] = "https://example.com/unsafe",
                },
                "/Events"
            );
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(response.Headers.Location!.OriginalString, Is.EqualTo($"/Events/Details/{eventId}"));
        }

        using var verification = isolated.Services.CreateScope();
        var database = verification.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.That(
            await database.Registrations.CountAsync(r =>
                r.EventId == fullId && r.Status == RegistrationStatus.Confirmed
            ),
            Is.EqualTo(1)
        );
        Assert.That(await database.Registrations.AnyAsync(r => r.EventId == expiredId), Is.False);
    }

    [Test]
    public async Task Student_can_register_cancel_and_reactivate_without_duplicate_rows()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        var client = isolated.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        int eventId;
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            eventId = await db
                .Events.Where(e => e.Title == "Build with AI Workshop")
                .Select(e => e.EventId)
                .SingleAsync();
        }

        var fields = new Dictionary<string, string>
        {
            ["eventId"] = eventId.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        var created = await client.PostFormAsync("/Registrations/Create", fields, "/Events");
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        int registrationId;
        string originalToken;
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var registration = await db.Registrations.SingleAsync(r => r.EventId == eventId);
            registrationId = registration.RegistrationId;
            originalToken = registration.CheckInToken;
            Assert.That(originalToken, Does.Match("^[A-HJ-NP-Z2-9]{6}$"));
            Assert.That(registration.Status, Is.EqualTo(RegistrationStatus.Confirmed));
        }

        await client.PostFormAsync("/Registrations/Create", fields, "/Events");
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.That(await db.Registrations.CountAsync(r => r.EventId == eventId), Is.EqualTo(1));
        }

        var cancelled = await client.PostFormAsync(
            $"/Registrations/Cancel/{registrationId}",
            new Dictionary<string, string>(),
            "/Events"
        );
        Assert.That(cancelled.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var registration = await db.Registrations.SingleAsync(r => r.RegistrationId == registrationId);
            Assert.That(registration.Status, Is.EqualTo(RegistrationStatus.Cancelled));
            registration.AttendanceStatus = AttendanceStatus.Present;
            registration.CheckedInAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }

        await client.PostFormAsync("/Registrations/Create", fields, "/Events");
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var registration = await db.Registrations.SingleAsync(r => r.EventId == eventId);
            Assert.That(registration.RegistrationId, Is.EqualTo(registrationId));
            Assert.That(registration.Status, Is.EqualTo(RegistrationStatus.Confirmed));
            Assert.That(registration.AttendanceStatus, Is.EqualTo(AttendanceStatus.Pending));
            Assert.That(registration.CheckedInAtUtc, Is.Null);
            Assert.That(registration.CheckInToken, Is.Not.EqualTo(originalToken));
        }
    }

    [Test]
    public async Task Posts_require_student_authorization_and_antiforgery()
    {
        var anonymous = _factory.CreateNoRedirectClient();
        var fields = new Dictionary<string, string> { ["eventId"] = "1" };
        var response = await anonymous.PostFormAsync("/Registrations/Create", fields);
        Assert.That(response.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));

        var student = _factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        Assert.That(
            (await student.PostFormAsync("/Registrations/Create", fields)).StatusCode,
            Is.EqualTo(HttpStatusCode.BadRequest)
        );
        Assert.That(
            (await student.PostFormAsync("/Registrations/Cancel/1", fields)).StatusCode,
            Is.EqualTo(HttpStatusCode.BadRequest)
        );

        var organizer = _factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        response = await organizer.PostFormAsync("/Registrations/Create", fields, "/Organizations/Manage");
        Assert.That(response.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));
    }

    [Test]
    public async Task Invalid_events_and_other_students_registration_are_inaccessible()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        var client = isolated.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        int pendingId;
        int otherRegistrationId;
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            pendingId = await db
                .Events.Where(e => e.Title == DemoDataSeeder.PendingEventTitle)
                .Select(e => e.EventId)
                .SingleAsync();
            var registration = await db.Registrations.FirstAsync();
            registration.UserId = await db
                .Users.Where(u => u.Email == DemoDataSeeder.AdminEmail)
                .Select(u => u.Id)
                .SingleAsync();
            otherRegistrationId = registration.RegistrationId;
            await db.SaveChangesAsync();
        }

        var fields = new Dictionary<string, string>
        {
            ["eventId"] = pendingId.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        Assert.That(
            (await client.PostFormAsync("/Registrations/Create", fields, "/Events")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound)
        );
        Assert.That(
            (
                await client.PostFormAsync(
                    $"/Registrations/Cancel/{otherRegistrationId}",
                    new Dictionary<string, string>(),
                    "/Events"
                )
            ).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound)
        );
    }
}
