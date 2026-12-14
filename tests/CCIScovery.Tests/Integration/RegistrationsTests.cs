using System.Net;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

public sealed class RegistrationsTests(CCIScoveryWebApplicationFactory factory)
    : IClassFixture<CCIScoveryWebApplicationFactory>
{
    [Fact]
    public async Task Mine_requires_a_student_and_shows_only_their_approved_event_registrations()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        var anonymous = isolated.CreateNoRedirectClient();
        var redirect = await anonymous.GetAsync("/Registrations/Mine");
        Assert.Contains("/Auth/Login", redirect.Headers.Location!.OriginalString);

        var organizer = isolated.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        redirect = await organizer.GetAsync("/Registrations/Mine");
        Assert.Contains("/Auth/AccessDenied", redirect.Headers.Location!.OriginalString);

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
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("AWS Cloud Practitioner Study Jam", html);
        Assert.Contains("Cancel registration", html);
        Assert.Contains("__RequestVerificationToken", html);
        Assert.DoesNotContain(DemoDataSeeder.PendingEventTitle, html);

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
        Assert.Contains("You have no registrations.", emptyHtml);
        Assert.DoesNotContain("AWS Cloud Practitioner Study Jam", emptyHtml);
    }

    [Fact]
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
        Assert.Contains("Page 1 of 2", first);
        Assert.Contains("Next", first);
        Assert.DoesNotContain("Pagination event 10", first);
        var second = await client.GetStringAsync("/Registrations/Mine?page=2");
        Assert.Contains("Page 2 of 2", second);
        Assert.Contains("Previous", second);
        Assert.Contains("Pagination event 10", second);
    }

    [Fact]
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
        Assert.Contains("Cancel registration", registeredHtml);
        Assert.Contains($"/Registrations/Cancel/{registrationId}", registeredHtml);
        Assert.DoesNotContain("Register for this event", registeredHtml);

        var cancelled = await student.PostFormAsync(
            $"/Registrations/Cancel/{registrationId}",
            new Dictionary<string, string>(),
            detailsUrl
        );
        Assert.Equal(HttpStatusCode.Redirect, cancelled.StatusCode);

        var afterCancelHtml = await student.GetStringAsync(detailsUrl);
        Assert.Contains("Register for this event", afterCancelHtml);
        Assert.Contains("/Registrations/Create", afterCancelHtml);
        Assert.DoesNotContain("Cancel registration", afterCancelHtml);

        var organizer = isolated.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var organizerDetails = await organizer.GetAsync(detailsUrl);
        Assert.Equal(HttpStatusCode.Redirect, organizerDetails.StatusCode);
        Assert.Contains("/Auth/AccessDenied", organizerDetails.Headers.Location!.OriginalString);

        var anonymousHtml = await isolated.CreateNoRedirectClient().GetStringAsync(detailsUrl);
        Assert.Contains("Sign in to register", anonymousHtml);
    }

    [Fact]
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
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Checked in", html);
        Assert.DoesNotContain("Cancel registration", html);
        Assert.DoesNotContain($"/Registrations/Cancel/{registrationId}", html);
    }

    [Fact]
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
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal($"/Events/Details/{eventId}", response.Headers.Location!.OriginalString);
        }

        using var verification = isolated.Services.CreateScope();
        var database = verification.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(
            1,
            await database.Registrations.CountAsync(r =>
                r.EventId == fullId && r.Status == RegistrationStatus.Confirmed
            )
        );
        Assert.False(await database.Registrations.AnyAsync(r => r.EventId == expiredId));
    }

    [Fact]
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
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        int registrationId;
        string originalToken;
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var registration = await db.Registrations.SingleAsync(r => r.EventId == eventId);
            registrationId = registration.RegistrationId;
            originalToken = registration.CheckInToken;
            Assert.Equal(32, originalToken.Length);
            Assert.Equal(RegistrationStatus.Confirmed, registration.Status);
        }

        await client.PostFormAsync("/Registrations/Create", fields, "/Events");
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(1, await db.Registrations.CountAsync(r => r.EventId == eventId));
        }

        var cancelled = await client.PostFormAsync(
            $"/Registrations/Cancel/{registrationId}",
            new Dictionary<string, string>(),
            "/Events"
        );
        Assert.Equal(HttpStatusCode.Redirect, cancelled.StatusCode);
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var registration = await db.Registrations.SingleAsync(r => r.RegistrationId == registrationId);
            Assert.Equal(RegistrationStatus.Cancelled, registration.Status);
            registration.AttendanceStatus = AttendanceStatus.Present;
            registration.CheckedInAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }

        await client.PostFormAsync("/Registrations/Create", fields, "/Events");
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var registration = await db.Registrations.SingleAsync(r => r.EventId == eventId);
            Assert.Equal(registrationId, registration.RegistrationId);
            Assert.Equal(RegistrationStatus.Confirmed, registration.Status);
            Assert.Equal(AttendanceStatus.Pending, registration.AttendanceStatus);
            Assert.Null(registration.CheckedInAtUtc);
            Assert.NotEqual(originalToken, registration.CheckInToken);
        }
    }

    [Fact]
    public async Task Posts_require_student_authorization_and_antiforgery()
    {
        var anonymous = factory.CreateNoRedirectClient();
        var fields = new Dictionary<string, string> { ["eventId"] = "1" };
        var response = await anonymous.PostFormAsync("/Registrations/Create", fields);
        Assert.Contains("/Auth/Login", response.Headers.Location!.OriginalString);

        var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await student.PostFormAsync("/Registrations/Create", fields)).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await student.PostFormAsync("/Registrations/Cancel/1", fields)).StatusCode
        );

        var organizer = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        response = await organizer.PostFormAsync("/Registrations/Create", fields, "/Organizations/Manage");
        Assert.Contains("/Auth/AccessDenied", response.Headers.Location!.OriginalString);
    }

    [Fact]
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
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await client.PostFormAsync("/Registrations/Create", fields, "/Events")).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.NotFound,
            (
                await client.PostFormAsync(
                    $"/Registrations/Cancel/{otherRegistrationId}",
                    new Dictionary<string, string>(),
                    "/Events"
                )
            ).StatusCode
        );
    }
}
