using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

public sealed class AttendanceTests(CCIScoveryWebApplicationFactory factory)
    : IClassFixture<CCIScoveryWebApplicationFactory>
{
    private const string AwsEvent = "AWS Cloud Practitioner Study Jam";

    // Reference matrices from Python qrcode 8.2, forced to Version 4-L, byte mode, mask 0, and a four-module border.
    [Theory]
    [InlineData(32, "18FBA35771C403AC350829FE350B7FBD34B03E6F5E9F335D9EC505554CC795A1")]
    [InlineData(48, "5916900E9761631BCF9B37DC9BB22C0E4F9847B9E37F03E94A3AABB9F6B0A22B")]
    [InlineData(64, "51EEB4405D59E21D67C66AE7B42AAAF506FB7C7F690D9E6465FFF65F51CC10C3")]
    public async Task Student_ticket_encodes_only_the_check_in_token(int length, string expectedMatrixHash)
    {
        var token = string.Concat(Enumerable.Repeat("0123456789ABCDEF", length / 16));
        var registrationId = await SetTicketAsync(token, RegistrationStatus.Confirmed);
        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        using var response = await student.GetAsync($"/Attendance/Ticket/{registrationId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains(AwsEvent, html);
        Assert.Contains($"<code>{token}</code>", html);
        Assert.Equal(expectedMatrixHash, TicketMatrixHash(html));
    }

    [Fact]
    public async Task Ticket_requires_a_student_and_a_confirmed_registration_they_own()
    {
        var registration = await RegistrationAsync(AwsEvent);
        using var anonymous = factory.CreateNoRedirectClient();
        using var signedOut = await anonymous.GetAsync($"/Attendance/Ticket/{registration.RegistrationId}");
        Assert.Equal(HttpStatusCode.Redirect, signedOut.StatusCode);
        Assert.Contains("/Auth/Login", signedOut.Headers.Location!.OriginalString);

        using var organizer = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        using var wrongRole = await organizer.GetAsync($"/Attendance/Ticket/{registration.RegistrationId}");
        Assert.Equal(HttpStatusCode.Redirect, wrongRole.StatusCode);
        Assert.Contains("/Auth/AccessDenied", wrongRole.Headers.Location!.OriginalString);

        using var anotherStudent = factory.CreateNoRedirectClient();
        using var signedUp = await anotherStudent.PostFormAsync(
            "/Auth/Register",
            new Dictionary<string, string>
            {
                ["FullName"] = "Another Student",
                ["Email"] = "attendance.student@example.test",
                ["Password"] = "Valid@Pass1",
                ["ConfirmPassword"] = "Valid@Pass1",
                ["AcceptTerms"] = "true",
            },
            "/Auth/Register"
        );
        Assert.True(signedUp.IssuedAuthCookie());
        using var someoneElses = await anotherStudent.GetAsync($"/Attendance/Ticket/{registration.RegistrationId}");
        Assert.Equal(HttpStatusCode.NotFound, someoneElses.StatusCode);

        var cancelledId = await SetTicketAsync(registration.CheckInToken, RegistrationStatus.Cancelled);
        try
        {
            using var student = factory.CreateNoRedirectClient();
            await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
            using var cancelled = await student.GetAsync($"/Attendance/Ticket/{cancelledId}");
            Assert.Equal(HttpStatusCode.NotFound, cancelled.StatusCode);
        }
        finally
        {
            await SetTicketAsync(registration.CheckInToken, RegistrationStatus.Confirmed);
        }
    }

    [Fact]
    public async Task Organizer_can_check_in_once_without_overwriting_the_original_timestamp()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        var registration = await RegistrationAsync(AwsEvent, isolated);
        using var client = isolated.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var scanUrl = $"/Attendance/Scan/{registration.EventId}";
        var before = await client.GetStringAsync(scanUrl);
        Assert.Contains("Checked in: 0 of 1 confirmed registrations", before);
        Assert.Contains("action=\"/Attendance/CheckIn\"", before);

        var earliest = DateTime.UtcNow;
        using var first = await client.PostFormAsync("/Attendance/CheckIn", CheckInFields(registration), scanUrl);
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        Assert.Equal(scanUrl, first.Headers.Location!.OriginalString);
        var checkedIn = await RegistrationAsync(AwsEvent, isolated);
        Assert.Equal(AttendanceStatus.Present, checkedIn.AttendanceStatus);
        Assert.InRange(checkedIn.CheckedInAtUtc.GetValueOrDefault(), earliest, DateTime.UtcNow);

        var after = await client.GetStringAsync(scanUrl);
        Assert.Contains("Attendance recorded.", after);
        Assert.Contains("Checked in: 1 of 1 confirmed registrations", after);
        using var repeat = await client.PostFormAsync("/Attendance/CheckIn", CheckInFields(registration), scanUrl);
        Assert.Equal(HttpStatusCode.Redirect, repeat.StatusCode);
        Assert.Contains("already checked in", await client.GetStringAsync(scanUrl));
        Assert.Equal(checkedIn.CheckedInAtUtc, (await RegistrationAsync(AwsEvent, isolated)).CheckedInAtUtc);
    }

    [Fact]
    public async Task Scan_and_check_in_enforce_roles_organization_ownership_and_antiforgery()
    {
        var ownEvent = await RegistrationAsync(AwsEvent);
        var otherEvent = await RegistrationAsync(DemoDataSeeder.FullEventTitle);
        var ownUrl = $"/Attendance/Scan/{ownEvent.EventId}";
        var otherUrl = $"/Attendance/Scan/{otherEvent.EventId}";
        using var organizer = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        using var ownPage = await organizer.GetAsync(ownUrl);
        using var otherPage = await organizer.GetAsync(otherUrl);
        Assert.Equal(HttpStatusCode.OK, ownPage.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otherPage.StatusCode);
        using var crossOrganization = await organizer.PostFormAsync(
            "/Attendance/CheckIn",
            CheckInFields(otherEvent),
            ownUrl
        );
        using var missingToken = await organizer.PostFormAsync("/Attendance/CheckIn", CheckInFields(ownEvent));
        Assert.Equal(HttpStatusCode.NotFound, crossOrganization.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missingToken.StatusCode);

        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        using var wrongRoleScan = await student.GetAsync(ownUrl);
        using var wrongRoleCheckIn = await student.PostFormAsync(
            "/Attendance/CheckIn",
            CheckInFields(ownEvent),
            "/Events"
        );
        Assert.Contains("/Auth/AccessDenied", wrongRoleScan.Headers.Location!.OriginalString);
        Assert.Contains("/Auth/AccessDenied", wrongRoleCheckIn.Headers.Location!.OriginalString);

        using var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        using var adminScan = await admin.GetAsync(ownUrl);
        using var adminCheckIn = await admin.PostFormAsync(
            "/Attendance/CheckIn",
            CheckInFields(ownEvent),
            "/Admin/Users"
        );
        Assert.Contains("/Auth/AccessDenied", adminScan.Headers.Location!.OriginalString);
        Assert.Contains("/Auth/AccessDenied", adminCheckIn.Headers.Location!.OriginalString);

        Assert.Equal(AttendanceStatus.Pending, (await RegistrationAsync(AwsEvent)).AttendanceStatus);
    }

    [Fact]
    public async Task Check_in_rejects_unknown_wrong_event_and_cancelled_tokens()
    {
        var ownEvent = await RegistrationAsync(AwsEvent);
        var otherEvent = await RegistrationAsync(DemoDataSeeder.FullEventTitle);
        var scanUrl = $"/Attendance/Scan/{ownEvent.EventId}";
        using var organizer = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        await SetTicketAsync(ownEvent.CheckInToken, RegistrationStatus.Cancelled);
        try
        {
            foreach (var token in new[] { "UNKNOWN", otherEvent.CheckInToken, ownEvent.CheckInToken })
            {
                var fields = CheckInFields(ownEvent);
                fields["token"] = token;
                using var response = await organizer.PostFormAsync("/Attendance/CheckIn", fields, scanUrl);
                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
                Assert.Equal(scanUrl, response.Headers.Location!.OriginalString);
                Assert.Contains("does not match a confirmed registration", await organizer.GetStringAsync(scanUrl));
            }

            var unchanged = await RegistrationAsync(AwsEvent);
            Assert.Equal(AttendanceStatus.Pending, unchanged.AttendanceStatus);
            Assert.Null(unchanged.CheckedInAtUtc);
        }
        finally
        {
            await SetTicketAsync(ownEvent.CheckInToken, RegistrationStatus.Confirmed);
        }
    }

    [Fact]
    public async Task Ticket_renders_a_dark_event_pass_with_status_qr_code_and_actions()
    {
        var registration = await RegistrationAsync(AwsEvent);
        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        var html = await student.GetStringAsync($"/Attendance/Ticket/{registration.RegistrationId}");

        Assert.Contains("class=\"cci-evpass\" data-state=\"valid\"", html);
        Assert.Contains("aria-labelledby=\"evpass-title\"", html);
        Assert.Contains(AwsEvent, html);
        Assert.Contains("Issued to", html);
        Assert.Contains("Philippine time (UTC+8)", html);
        Assert.Contains("alt=\"QR code for your check-in code\"", html);
        Assert.Contains($"data-copy-token=\"{registration.CheckInToken}\"", html);
        Assert.Contains("data-copy-status", html);
        Assert.Contains("data-ticket-print", html);
        Assert.Contains("/Registrations/Mine", html);
        Assert.Contains($"/Events/Details/{registration.EventId}", html);
        Assert.DoesNotContain("cci-pass", html);
    }

    [Theory]
    [InlineData(AttendanceStatus.Present, "checked-in", "Checked in")]
    [InlineData(AttendanceStatus.Absent, "absent", "Marked absent")]
    public async Task Ticket_shows_the_attendance_state(AttendanceStatus status, string state, string label)
    {
        var registration = await RegistrationAsync(AwsEvent);
        await SetAttendanceAsync(registration.RegistrationId, status);
        try
        {
            using var student = factory.CreateNoRedirectClient();
            await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

            var html = await student.GetStringAsync($"/Attendance/Ticket/{registration.RegistrationId}");

            Assert.Contains($"class=\"cci-evpass\" data-state=\"{state}\"", html);
            Assert.Contains(label, html);
            Assert.Contains($"<code>{registration.CheckInToken}</code>", html);
        }
        finally
        {
            await SetAttendanceAsync(registration.RegistrationId, registration.AttendanceStatus);
        }
    }

    private async Task SetAttendanceAsync(int registrationId, AttendanceStatus status)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var registration = await db.Registrations.SingleAsync(r => r.RegistrationId == registrationId);
        registration.AttendanceStatus = status;
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Check_in_accepts_lowercase_token_and_marks_attendance_present()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var seeded = await db.Registrations.SingleAsync(r => r.Event.Title == AwsEvent);
            seeded.CheckInToken = "ABCDEF0123456789ABCDEF0123456789";
            await db.SaveChangesAsync();
        }

        var registration = await RegistrationAsync(AwsEvent, isolated);
        var lowercaseToken = new string(registration.CheckInToken.Select(char.ToLowerInvariant).ToArray());
        Assert.NotEqual(registration.CheckInToken, lowercaseToken);

        using var organizer = isolated.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var scanUrl = $"/Attendance/Scan/{registration.EventId}";
        var fields = CheckInFields(registration);
        fields["token"] = lowercaseToken;

        using var response = await organizer.PostFormAsync("/Attendance/CheckIn", fields, scanUrl);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(scanUrl, response.Headers.Location!.OriginalString);

        var checkedIn = await RegistrationAsync(AwsEvent, isolated);
        Assert.Equal(AttendanceStatus.Present, checkedIn.AttendanceStatus);
        Assert.NotNull(checkedIn.CheckedInAtUtc);
    }

    [Fact]
    public async Task Scan_shows_closed_notice_and_omits_form_for_ended_event()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        int endedEventId;
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var evt = await db.Events.SingleAsync(e => e.Title == AwsEvent);
            evt.StartDateUtc = DateTime.UtcNow.AddDays(-2);
            evt.EndDateUtc = DateTime.UtcNow.AddDays(-1);
            evt.RegistrationDeadlineUtc = DateTime.UtcNow.AddDays(-3);
            await db.SaveChangesAsync();
            endedEventId = evt.EventId;
        }

        using var organizer = isolated.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        using var response = await organizer.GetAsync($"/Attendance/Scan/{endedEventId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Attendance check-in is closed because this event has ended.", html);
        Assert.DoesNotContain("action=\"/Attendance/CheckIn\"", html);
        Assert.DoesNotContain("name=\"token\"", html);
    }

    private async Task<Registration> RegistrationAsync(
        string eventTitle,
        CCIScoveryWebApplicationFactory? application = null
    )
    {
        using var scope = (application ?? factory).Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Registrations.AsNoTracking().SingleAsync(r => r.Event.Title == eventTitle);
    }

    private async Task<int> SetTicketAsync(string token, RegistrationStatus status)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var registration = await db.Registrations.SingleAsync(r => r.Event.Title == AwsEvent);
        registration.CheckInToken = token;
        registration.Status = status;
        await db.SaveChangesAsync();
        return registration.RegistrationId;
    }

    private static Dictionary<string, string> CheckInFields(Registration registration) =>
        new()
        {
            ["eventId"] = registration.EventId.ToString(CultureInfo.InvariantCulture),
            ["token"] = registration.CheckInToken,
        };

    private static string TicketMatrixHash(string html)
    {
        const int svgSize = 41;
        var fragments = WebUtility.HtmlDecode(html).Split("data:image/svg+xml;base64,", StringSplitOptions.None);
        Assert.Equal(2, fragments.Length);
        var encoded = fragments[1].Split('"', 2)[0];
        var svg = XElement.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
        Assert.Equal("0 0 41 41", svg.Attribute("viewBox")?.Value);
        var path = svg.Elements(svg.Name.Namespace + "path").Last().Attribute("d")!.Value;
        var matrix = Enumerable.Repeat('0', svgSize * svgSize).ToArray();
        foreach (var module in path.Split('M', StringSplitOptions.RemoveEmptyEntries))
        {
            var position = module.Split('h', 2)[0].Split(',');
            var x = int.Parse(position[0], CultureInfo.InvariantCulture);
            var y = int.Parse(position[1], CultureInfo.InvariantCulture);
            matrix[y * svgSize + x] = '1';
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(matrix)));
    }
}
