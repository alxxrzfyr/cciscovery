using System.Net;
using System.Security.Claims;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Controllers;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using CCIScovery.Web.Models.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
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
        using var scope = isolated.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userId = await db.Users.Where(u => u.Email == DemoDataSeeder.StudentEmail).Select(u => u.Id).SingleAsync();
        var registration = await db
            .Registrations.Include(r => r.Event)
            .SingleAsync(r => r.UserId == userId && r.Event.Title == "AWS Cloud Practitioner Study Jam");
        db.Bookmarks.Add(new Bookmark { EventId = registration.EventId, UserId = userId });
        await db.SaveChangesAsync();

        var controller = new EventsController(db, TimeProvider.System)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(
                        new ClaimsIdentity(
                            [
                                new Claim(
                                    ClaimTypes.NameIdentifier,
                                    userId.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                ),
                                new Claim(ClaimTypes.Role, AppRoles.Student),
                            ],
                            "Test"
                        )
                    ),
                },
            },
        };

        var result = Assert.IsType<ViewResult>(await controller.Details(registration.EventId, CancellationToken.None));
        var model = Assert.IsType<EventDetailViewModel>(result.Model);
        Assert.True(model.IsRegistered);
        Assert.Equal(registration.RegistrationId, model.CurrentRegistrationId);
        Assert.True(model.IsBookmarked);

        registration.Status = RegistrationStatus.Cancelled;
        await db.SaveChangesAsync();
        result = Assert.IsType<ViewResult>(await controller.Details(registration.EventId, CancellationToken.None));
        model = Assert.IsType<EventDetailViewModel>(result.Model);
        Assert.False(model.IsRegistered);
        Assert.Null(model.CurrentRegistrationId);
        Assert.True(model.IsBookmarked);

        controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
        result = Assert.IsType<ViewResult>(await controller.Details(registration.EventId, CancellationToken.None));
        model = Assert.IsType<EventDetailViewModel>(result.Model);
        Assert.False(model.IsRegistered);
        Assert.Null(model.CurrentRegistrationId);
        Assert.False(model.IsBookmarked);
    }

    [Fact]
    public async Task Full_and_expired_events_are_rejected_and_external_return_urls_are_not_followed()
    {
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        int fullId;
        int expiredId;
        using (var scope = factory.Services.CreateScope())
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
                "/Auth/Login"
            );
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal($"/Events/Details/{eventId}", response.Headers.Location!.OriginalString);
        }

        using var verification = factory.Services.CreateScope();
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
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        int eventId;
        using (var scope = factory.Services.CreateScope())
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
        var created = await client.PostFormAsync("/Registrations/Create", fields, "/Auth/Login");
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        int registrationId;
        string originalToken;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var registration = await db.Registrations.SingleAsync(r => r.EventId == eventId);
            registrationId = registration.RegistrationId;
            originalToken = registration.CheckInToken;
            Assert.Equal(32, originalToken.Length);
            Assert.Equal(RegistrationStatus.Confirmed, registration.Status);
        }

        await client.PostFormAsync("/Registrations/Create", fields, "/Auth/Login");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(1, await db.Registrations.CountAsync(r => r.EventId == eventId));
        }

        var cancelled = await client.PostFormAsync(
            $"/Registrations/Cancel/{registrationId}",
            new Dictionary<string, string>(),
            "/Auth/Login"
        );
        Assert.Equal(HttpStatusCode.Redirect, cancelled.StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var registration = await db.Registrations.SingleAsync(r => r.RegistrationId == registrationId);
            Assert.Equal(RegistrationStatus.Cancelled, registration.Status);
            registration.AttendanceStatus = AttendanceStatus.Present;
            registration.CheckedInAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }

        await client.PostFormAsync("/Registrations/Create", fields, "/Auth/Login");
        using (var scope = factory.Services.CreateScope())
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
        response = await organizer.PostFormAsync("/Registrations/Create", fields, "/Auth/Login");
        Assert.Contains("/Auth/AccessDenied", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Invalid_events_and_other_students_registration_are_inaccessible()
    {
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        int pendingId;
        int otherRegistrationId;
        using (var scope = factory.Services.CreateScope())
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
            (await client.PostFormAsync("/Registrations/Create", fields, "/Auth/Login")).StatusCode
        );
        Assert.Equal(
            HttpStatusCode.NotFound,
            (
                await client.PostFormAsync(
                    $"/Registrations/Cancel/{otherRegistrationId}",
                    new Dictionary<string, string>(),
                    "/Auth/Login"
                )
            ).StatusCode
        );
    }
}
