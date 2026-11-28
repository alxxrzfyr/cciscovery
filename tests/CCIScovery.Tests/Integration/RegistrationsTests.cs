using System.Net;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

public sealed class RegistrationsTests(CCIScoveryWebApplicationFactory factory)
    : IClassFixture<CCIScoveryWebApplicationFactory>
{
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
