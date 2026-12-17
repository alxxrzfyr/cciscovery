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

[TestFixture]
public sealed class AttendanceTests : IDisposable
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

    private const string AwsEvent = "AWS Cloud Practitioner Study Jam";

    // Reference matrices from Python qrcode 8.2, forced to Version 4-L, byte mode, mask 0, and a four-module border.
    [TestCase(32, "18FBA35771C403AC350829FE350B7FBD34B03E6F5E9F335D9EC505554CC795A1")]
    [TestCase(48, "5916900E9761631BCF9B37DC9BB22C0E4F9847B9E37F03E94A3AABB9F6B0A22B")]
    [TestCase(64, "51EEB4405D59E21D67C66AE7B42AAAF506FB7C7F690D9E6465FFF65F51CC10C3")]
    public async Task Student_ticket_encodes_only_the_check_in_token(int length, string expectedMatrixHash)
    {
        var token = string.Concat(Enumerable.Repeat("0123456789ABCDEF", length / 16));
        var registrationId = await SetTicketAsync(token, RegistrationStatus.Confirmed);
        using var student = _factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        using var response = await student.GetAsync($"/Attendance/Ticket/{registrationId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain(AwsEvent));
        Assert.That(html, Does.Contain($"<code>{token}</code>"));
        Assert.That(TicketMatrixHash(html), Is.EqualTo(expectedMatrixHash));
    }

    [Test]
    public async Task Ticket_requires_a_student_and_a_confirmed_registration_they_own()
    {
        var registration = await RegistrationAsync(AwsEvent);
        using var anonymous = _factory.CreateNoRedirectClient();
        using var signedOut = await anonymous.GetAsync($"/Attendance/Ticket/{registration.RegistrationId}");
        Assert.That(signedOut.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(signedOut.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));

        using var organizer = _factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        using var wrongRole = await organizer.GetAsync($"/Attendance/Ticket/{registration.RegistrationId}");
        Assert.That(wrongRole.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(wrongRole.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        using var anotherStudent = _factory.CreateNoRedirectClient();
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
        Assert.That(signedUp.IssuedAuthCookie(), Is.True);
        using var someoneElses = await anotherStudent.GetAsync($"/Attendance/Ticket/{registration.RegistrationId}");
        Assert.That(someoneElses.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        var cancelledId = await SetTicketAsync(registration.CheckInToken, RegistrationStatus.Cancelled);
        try
        {
            using var student = _factory.CreateNoRedirectClient();
            await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
            using var cancelled = await student.GetAsync($"/Attendance/Ticket/{cancelledId}");
            Assert.That(cancelled.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        }
        finally
        {
            await SetTicketAsync(registration.CheckInToken, RegistrationStatus.Confirmed);
        }
    }

    [Test]
    public async Task Organizer_can_check_in_once_without_overwriting_the_original_timestamp()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        await ShiftEventIntoCheckInWindowAsync(isolated, AwsEvent);
        var registration = await RegistrationAsync(AwsEvent, isolated);
        using var client = isolated.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var scanUrl = $"/Attendance/Scan/{registration.EventId}";
        var before = await client.GetStringAsync(scanUrl);
        Assert.That(before, Does.Contain("Checked in: 0 of 1 confirmed registrations"));
        Assert.That(before, Does.Contain("action=\"/Attendance/CheckIn\""));

        var earliest = DateTime.UtcNow;
        using var first = await client.PostFormAsync("/Attendance/CheckIn", CheckInFields(registration), scanUrl);
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(first.Headers.Location!.OriginalString, Is.EqualTo(scanUrl));
        var checkedIn = await RegistrationAsync(AwsEvent, isolated);
        Assert.That(checkedIn.AttendanceStatus, Is.EqualTo(AttendanceStatus.Present));
        Assert.That(checkedIn.CheckedInAtUtc.GetValueOrDefault(), Is.InRange(earliest, DateTime.UtcNow));

        var after = await client.GetStringAsync(scanUrl);
        Assert.That(after, Does.Contain("Attendance recorded."));
        Assert.That(after, Does.Contain("Checked in: 1 of 1 confirmed registrations"));
        using var repeat = await client.PostFormAsync("/Attendance/CheckIn", CheckInFields(registration), scanUrl);
        Assert.That(repeat.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await client.GetStringAsync(scanUrl), Does.Contain("already checked in"));
        Assert.That((await RegistrationAsync(AwsEvent, isolated)).CheckedInAtUtc, Is.EqualTo(checkedIn.CheckedInAtUtc));
    }

    [Test]
    public async Task Scan_and_check_in_enforce_roles_organization_ownership_and_antiforgery()
    {
        var ownEvent = await RegistrationAsync(AwsEvent);
        var otherEvent = await RegistrationAsync(DemoDataSeeder.FullEventTitle);
        var ownUrl = $"/Attendance/Scan/{ownEvent.EventId}";
        var otherUrl = $"/Attendance/Scan/{otherEvent.EventId}";
        using var organizer = _factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        using var ownPage = await organizer.GetAsync(ownUrl);
        using var otherPage = await organizer.GetAsync(otherUrl);
        Assert.That(ownPage.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(otherPage.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var crossOrganization = await organizer.PostFormAsync(
            "/Attendance/CheckIn",
            CheckInFields(otherEvent),
            ownUrl
        );
        using var missingToken = await organizer.PostFormAsync("/Attendance/CheckIn", CheckInFields(ownEvent));
        Assert.That(crossOrganization.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(missingToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var student = _factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        using var wrongRoleScan = await student.GetAsync(ownUrl);
        using var wrongRoleCheckIn = await student.PostFormAsync(
            "/Attendance/CheckIn",
            CheckInFields(ownEvent),
            "/Events"
        );
        Assert.That(wrongRoleScan.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));
        Assert.That(wrongRoleCheckIn.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        using var admin = _factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        using var adminScan = await admin.GetAsync(ownUrl);
        using var adminCheckIn = await admin.PostFormAsync(
            "/Attendance/CheckIn",
            CheckInFields(ownEvent),
            "/Admin/Users"
        );
        Assert.That(adminScan.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));
        Assert.That(adminCheckIn.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        Assert.That((await RegistrationAsync(AwsEvent)).AttendanceStatus, Is.EqualTo(AttendanceStatus.Pending));
    }

    [Test]
    public async Task Check_in_rejects_unknown_wrong_event_and_cancelled_tokens()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        await ShiftEventIntoCheckInWindowAsync(isolated, AwsEvent);
        var ownEvent = await RegistrationAsync(AwsEvent, isolated);
        var otherEvent = await RegistrationAsync(DemoDataSeeder.FullEventTitle, isolated);
        var scanUrl = $"/Attendance/Scan/{ownEvent.EventId}";
        using var organizer = isolated.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        await SetTicketAsync(ownEvent.CheckInToken, RegistrationStatus.Cancelled, isolated);
        foreach (var token in new[] { "UNKNOWN", otherEvent.CheckInToken, ownEvent.CheckInToken })
        {
            var fields = CheckInFields(ownEvent);
            fields["token"] = token;
            using var response = await organizer.PostFormAsync("/Attendance/CheckIn", fields, scanUrl);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
            Assert.That(response.Headers.Location!.OriginalString, Is.EqualTo(scanUrl));
            Assert.That(
                await organizer.GetStringAsync(scanUrl),
                Does.Contain("does not match a confirmed registration")
            );
        }

        var unchanged = await RegistrationAsync(AwsEvent, isolated);
        Assert.That(unchanged.AttendanceStatus, Is.EqualTo(AttendanceStatus.Pending));
        Assert.That(unchanged.CheckedInAtUtc, Is.Null);
    }

    [Test]
    public async Task Ticket_renders_a_dark_event_pass_with_status_qr_code_and_actions()
    {
        var registration = await RegistrationAsync(AwsEvent);
        using var student = _factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        var html = await student.GetStringAsync($"/Attendance/Ticket/{registration.RegistrationId}");

        Assert.That(html, Does.Contain("class=\"cci-evpass\" data-state=\"valid\""));
        Assert.That(html, Does.Contain("aria-labelledby=\"evpass-title\""));
        Assert.That(html, Does.Contain(AwsEvent));
        Assert.That(html, Does.Contain("Issued to"));
        Assert.That(html, Does.Contain("Philippine time (UTC+8)"));
        Assert.That(html, Does.Contain("alt=\"QR code for your check-in code\""));
        Assert.That(html, Does.Contain($"data-copy-token=\"{registration.CheckInToken}\""));
        Assert.That(html, Does.Contain("data-copy-status"));
        Assert.That(html, Does.Contain("data-ticket-print"));
        Assert.That(html, Does.Contain("/Registrations/Mine"));
        Assert.That(html, Does.Contain($"/Events/Details/{registration.EventId}"));
        Assert.That(html, Does.Not.Contain("cci-pass"));
    }

    [TestCase(AttendanceStatus.Present, "checked-in", "Checked in")]
    [TestCase(AttendanceStatus.Absent, "absent", "Marked absent")]
    public async Task Ticket_shows_the_attendance_state(AttendanceStatus status, string state, string label)
    {
        var registration = await RegistrationAsync(AwsEvent);
        await SetAttendanceAsync(registration.RegistrationId, status);
        try
        {
            using var student = _factory.CreateNoRedirectClient();
            await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

            var html = await student.GetStringAsync($"/Attendance/Ticket/{registration.RegistrationId}");

            Assert.That(html, Does.Contain($"class=\"cci-evpass\" data-state=\"{state}\""));
            Assert.That(html, Does.Contain(label));
            Assert.That(html, Does.Contain($"<code>{registration.CheckInToken}</code>"));
        }
        finally
        {
            await SetAttendanceAsync(registration.RegistrationId, registration.AttendanceStatus);
        }
    }

    private async Task SetAttendanceAsync(int registrationId, AttendanceStatus status)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var registration = await db.Registrations.SingleAsync(r => r.RegistrationId == registrationId);
        registration.AttendanceStatus = status;
        await db.SaveChangesAsync();
    }

    [Test]
    public async Task Check_in_accepts_lowercase_token_and_marks_attendance_present()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        await ShiftEventIntoCheckInWindowAsync(isolated, AwsEvent);
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var seeded = await db.Registrations.SingleAsync(r => r.Event.Title == AwsEvent);
            seeded.CheckInToken = "ABCDEF0123456789ABCDEF0123456789";
            await db.SaveChangesAsync();
        }

        var registration = await RegistrationAsync(AwsEvent, isolated);
        var lowercaseToken = new string(registration.CheckInToken.Select(char.ToLowerInvariant).ToArray());
        Assert.That(lowercaseToken, Is.Not.EqualTo(registration.CheckInToken));

        using var organizer = isolated.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var scanUrl = $"/Attendance/Scan/{registration.EventId}";
        var fields = CheckInFields(registration);
        fields["token"] = lowercaseToken;

        using var response = await organizer.PostFormAsync("/Attendance/CheckIn", fields, scanUrl);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Is.EqualTo(scanUrl));

        var checkedIn = await RegistrationAsync(AwsEvent, isolated);
        Assert.That(checkedIn.AttendanceStatus, Is.EqualTo(AttendanceStatus.Present));
        Assert.That(checkedIn.CheckedInAtUtc, Is.Not.Null);
    }

    [Test]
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
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("Attendance check-in is closed because this event has ended."));
        Assert.That(html, Does.Not.Contain("action=\"/Attendance/CheckIn\""));
        Assert.That(html, Does.Not.Contain("name=\"token\""));
    }

    [Test]
    public async Task Check_in_is_blocked_more_than_two_hours_before_start_and_allowed_within_two_hours()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        var registration = await RegistrationAsync(AwsEvent, isolated);
        var scanUrl = $"/Attendance/Scan/{registration.EventId}";

        using var organizer = isolated.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        // Seeded AwsEvent starts 5 days from now -> check-in must be closed/not yet open.
        using var earlyScan = await organizer.GetAsync(scanUrl);
        Assert.That(earlyScan.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var earlyHtml = await earlyScan.Content.ReadAsStringAsync();
        Assert.That(earlyHtml, Does.Contain("Attendance check-in opens 2 hours before the event starts"));
        Assert.That(earlyHtml, Does.Not.Contain("action=\"/Attendance/CheckIn\""));

        using var earlyPost = await organizer.PostFormAsync(
            "/Attendance/CheckIn",
            CheckInFields(registration),
            tokenFromPage: "/Organizations/Manage"
        );
        Assert.That(earlyPost.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(earlyPost.Headers.Location!.OriginalString, Is.EqualTo(scanUrl));
        Assert.That(
            (await RegistrationAsync(AwsEvent, isolated)).AttendanceStatus,
            Is.EqualTo(AttendanceStatus.Pending)
        );

        var earlyRedirectHtml = await organizer.GetStringAsync(scanUrl);
        Assert.That(earlyRedirectHtml, Does.Contain("Attendance check-in is not open yet."));

        // Move event within the 2-hour pre-start window -> check-in succeeds.
        await ShiftEventIntoCheckInWindowAsync(isolated, AwsEvent, startOffset: TimeSpan.FromHours(1));
        using var validPost = await organizer.PostFormAsync(
            "/Attendance/CheckIn",
            CheckInFields(registration),
            scanUrl
        );
        Assert.That(validPost.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(
            (await RegistrationAsync(AwsEvent, isolated)).AttendanceStatus,
            Is.EqualTo(AttendanceStatus.Present)
        );
    }

    private static async Task ShiftEventIntoCheckInWindowAsync(
        CCIScoveryWebApplicationFactory factory,
        string eventTitle,
        TimeSpan? startOffset = null
    )
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var evt = await db.Events.SingleAsync(e => e.Title == eventTitle);
        var now = DateTime.UtcNow;
        evt.StartDateUtc = now + (startOffset ?? TimeSpan.FromMinutes(30));
        evt.EndDateUtc = evt.StartDateUtc.AddHours(3);
        await db.SaveChangesAsync();
    }

    private async Task<Registration> RegistrationAsync(
        string eventTitle,
        CCIScoveryWebApplicationFactory? application = null
    )
    {
        using var scope = (application ?? _factory).Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Registrations.AsNoTracking().SingleAsync(r => r.Event.Title == eventTitle);
    }

    private async Task<int> SetTicketAsync(
        string token,
        RegistrationStatus status,
        CCIScoveryWebApplicationFactory? application = null
    )
    {
        using var scope = (application ?? _factory).Services.CreateScope();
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
        Assert.That(fragments.Length, Is.EqualTo(2));
        var encoded = fragments[1].Split('"', 2)[0];
        var svg = XElement.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
        Assert.That(svg.Attribute("viewBox")?.Value, Is.EqualTo("0 0 41 41"));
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
