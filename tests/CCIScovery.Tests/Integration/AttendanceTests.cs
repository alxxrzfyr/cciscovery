using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Helpers;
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
    public async Task Online_event_ticket_has_no_qr_or_code_and_scan_endpoints_reject_it()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        int onlineEventId;
        int registrationId;
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var evt = await db.Events.SingleAsync(e => e.Title == "Web Security Tech Talk");
            Assert.That(evt.EventType, Is.EqualTo(EventType.Online));
            onlineEventId = evt.EventId;
            var student = await db.Users.SingleAsync(u => u.Email == DemoDataSeeder.StudentEmail);
            var registration = new Registration
            {
                EventId = evt.EventId,
                UserId = student.Id,
                Status = RegistrationStatus.Confirmed,
                CheckInToken = CheckInTokenGenerator.Generate(),
            };
            db.Registrations.Add(registration);
            await db.SaveChangesAsync();
            registrationId = registration.RegistrationId;
        }

        using (var student = isolated.CreateNoRedirectClient())
        {
            await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
            var ticketHtml = await student.GetStringAsync($"/Attendance/Ticket/{registrationId}");
            Assert.That(ticketHtml, Does.Contain("Online event"));
            Assert.That(ticketHtml, Does.Not.Contain("data:image/svg+xml;base64,"));
            Assert.That(ticketHtml, Does.Not.Contain("data-copy-token"));
            Assert.That(ticketHtml, Does.Not.Contain("alt=\"QR code for your check-in code\""));
            Assert.That(ticketHtml, Does.Not.Contain("Manual entry code"));
        }

        using var ibits = isolated.CreateNoRedirectClient();
        await ibits.LoginAsync(DemoDataSeeder.IbitsOrganizerEmail, DemoDataSeeder.OrganizerPassword);
        using var scan = await ibits.GetAsync($"/Attendance/Scan/{onlineEventId}");
        Assert.That(scan.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        var manageHtml = await ibits.GetStringAsync("/Organizations/Manage");
        Assert.That(manageHtml, Does.Not.Contain($"/Attendance/Scan/{onlineEventId}"));
        var participantsHtml = await ibits.GetStringAsync($"/Organizations/Events/Participants/{onlineEventId}");
        Assert.That(participantsHtml, Does.Not.Contain("Check in attendees"));

        var checkInFields = new Dictionary<string, string>
        {
            ["eventId"] = onlineEventId.ToString(CultureInfo.InvariantCulture),
            ["token"] = CheckInTokenGenerator.Generate(),
        };
        using var directPost = await ibits.PostFormAsync(
            "/Attendance/CheckIn",
            checkInFields,
            tokenFromPage: "/Organizations/Manage"
        );
        Assert.That(directPost.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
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
        Assert.That(before, Does.Contain("data-qr-scanner"));
        Assert.That(before, Does.Contain("data-scanner-disabled=\"false\""));
        Assert.That(before, Does.Contain("Enter code instead"));
        Assert.That(before, Does.Not.Contain("handheld").IgnoreCase);
        Assert.That(before, Does.Not.Contain("<script src=\"http").IgnoreCase);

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
    public async Task Check_in_rejects_invalid_unknown_wrong_event_and_cancelled_tokens_with_distinct_states()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        await ShiftEventIntoCheckInWindowAsync(isolated, AwsEvent);
        var ownEvent = await RegistrationAsync(AwsEvent, isolated);
        var otherEvent = await RegistrationAsync(DemoDataSeeder.FullEventTitle, isolated);
        var scanUrl = $"/Attendance/Scan/{ownEvent.EventId}";
        using var organizer = isolated.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var antiforgeryToken = await organizer.GetAntiforgeryTokenAsync(scanUrl);

        async Task AssertRejectedAsync(string token, string reason, string expectedMessage)
        {
            using var response = await PostJsonCheckInAsync(organizer, ownEvent.EventId, token, antiforgeryToken);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = json.RootElement;
            Assert.That(root.GetProperty("status").GetString(), Is.EqualTo("error"));
            Assert.That(root.GetProperty("reason").GetString(), Is.EqualTo(reason));
            Assert.That(root.GetProperty("message").GetString(), Does.Contain(expectedMessage));
            Assert.That(root.GetProperty("presentCount").GetInt32(), Is.EqualTo(0));
        }

        await AssertRejectedAsync("BAD-TOK", "invalid", "Enter a valid check-in token.");
        await AssertRejectedAsync("BADTOK", "unknown", "does not match a confirmed registration");
        await AssertRejectedAsync(otherEvent.CheckInToken, "wrong-event", "belongs to a different event");

        await SetTicketAsync(ownEvent.CheckInToken, RegistrationStatus.Cancelled, isolated);
        await AssertRejectedAsync(ownEvent.CheckInToken, "cancelled", "has been cancelled");

        var unchanged = await RegistrationAsync(AwsEvent, isolated);
        Assert.That(unchanged.AttendanceStatus, Is.EqualTo(AttendanceStatus.Pending));
        Assert.That(unchanged.CheckedInAtUtc, Is.Null);
    }

    [Test]
    public async Task Scan_page_renders_required_camera_controls_without_peripheral_copy_or_external_scripts()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        await ShiftEventIntoCheckInWindowAsync(isolated, AwsEvent);
        var registration = await RegistrationAsync(AwsEvent, isolated);
        using var organizer = isolated.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        var html = await organizer.GetStringAsync($"/Attendance/Scan/{registration.EventId}");

        Assert.That(html, Does.Contain("data-qr-scanner"));
        Assert.That(html, Does.Contain("playsinline"));
        Assert.That(html, Does.Contain(" muted"));
        Assert.That(html, Does.Contain("Switch camera"));
        Assert.That(html, Does.Contain("Enter code instead"));
        Assert.That(html, Does.Contain("name=\"token\""));
        Assert.That(html, Does.Match("/js/attendance-scanner\\.js\\?v="));
        Assert.That(html, Does.Match("/lib/jsqr/jsQR\\.min\\.js\\?v="));
        Assert.That(html, Does.Not.Contain("handheld").IgnoreCase);
        Assert.That(html, Does.Not.Contain("Select camera"));
        Assert.That(html, Does.Not.Contain("src=\"http").IgnoreCase);
        Assert.That(html, Does.Not.Contain("src='http").IgnoreCase);
    }

    [Test]
    public async Task Check_in_accepts_lowercase_legacy_six_character_code_with_letter_l()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        await ShiftEventIntoCheckInWindowAsync(isolated, AwsEvent);
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var registration = await db.Registrations.SingleAsync(r => r.Event.Title == AwsEvent);
            registration.CheckInToken = "L2M3N4";
            await db.SaveChangesAsync();
        }

        var seeded = await RegistrationAsync(AwsEvent, isolated);
        using var organizer = isolated.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var scanUrl = $"/Attendance/Scan/{seeded.EventId}";
        var fields = CheckInFields(seeded);
        fields["token"] = "l2m3n4";

        using var response = await organizer.PostFormAsync("/Attendance/CheckIn", fields, scanUrl);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Is.EqualTo(scanUrl));
        var checkedIn = await RegistrationAsync(AwsEvent, isolated);
        Assert.That(checkedIn.AttendanceStatus, Is.EqualTo(AttendanceStatus.Present));
        Assert.That(checkedIn.CheckedInAtUtc, Is.Not.Null);
    }

    [Test]
    public async Task Organizer_can_manually_close_and_reopen_check_in_with_ownership_enforced()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        await ShiftEventIntoCheckInWindowAsync(isolated, AwsEvent);
        var registration = await RegistrationAsync(AwsEvent, isolated);
        var scanUrl = $"/Attendance/Scan/{registration.EventId}";
        var closeFields = new Dictionary<string, string>
        {
            ["eventId"] = registration.EventId.ToString(CultureInfo.InvariantCulture),
        };

        using var organizer = isolated.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        Assert.That(await organizer.GetStringAsync(scanUrl), Does.Contain("Close check-in"));

        using var student = isolated.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        using var studentClose = await student.PostFormAsync("/Attendance/CloseCheckIn", closeFields, "/Events");
        Assert.That(studentClose.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(studentClose.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        using var otherOrganizer = isolated.CreateNoRedirectClient();
        await otherOrganizer.LoginAsync(DemoDataSeeder.GdgOrganizerEmail, DemoDataSeeder.OrganizerPassword);
        using var otherClose = await otherOrganizer.PostFormAsync(
            "/Attendance/CloseCheckIn",
            closeFields,
            "/Organizations/Manage"
        );
        Assert.That(otherClose.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        using var close = await organizer.PostFormAsync("/Attendance/CloseCheckIn", closeFields, scanUrl);
        Assert.That(close.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(close.Headers.Location!.OriginalString, Is.EqualTo(scanUrl));
        var closedHtml = await organizer.GetStringAsync(scanUrl);
        Assert.That(closedHtml, Does.Contain("Attendance check-in has been manually closed by the organizer."));
        Assert.That(closedHtml, Does.Contain("data-scanner-disabled=\"true\""));
        Assert.That(closedHtml, Does.Contain("Reopen check-in"));
        Assert.That(closedHtml, Does.Contain("data-qr-scanner"));
        Assert.That(closedHtml, Does.Not.Contain("action=\"/Attendance/CheckIn\""));
        Assert.That(closedHtml, Does.Not.Contain("name=\"token\""));

        using var blocked = await organizer.PostFormAsync("/Attendance/CheckIn", CheckInFields(registration), scanUrl);
        Assert.That(blocked.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(
            (await RegistrationAsync(AwsEvent, isolated)).AttendanceStatus,
            Is.EqualTo(AttendanceStatus.Pending)
        );
        Assert.That(await organizer.GetStringAsync(scanUrl), Does.Contain("manually closed by the organizer"));

        using var reopen = await organizer.PostFormAsync("/Attendance/ReopenCheckIn", closeFields, scanUrl);
        Assert.That(reopen.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(reopen.Headers.Location!.OriginalString, Is.EqualTo(scanUrl));
        var reopenedHtml = await organizer.GetStringAsync(scanUrl);
        Assert.That(reopenedHtml, Does.Contain("Close check-in"));
        Assert.That(reopenedHtml, Does.Contain("action=\"/Attendance/CheckIn\""));

        using var accepted = await organizer.PostFormAsync("/Attendance/CheckIn", CheckInFields(registration), scanUrl);
        Assert.That(accepted.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(
            (await RegistrationAsync(AwsEvent, isolated)).AttendanceStatus,
            Is.EqualTo(AttendanceStatus.Present)
        );
    }

    [Test]
    public async Task Check_in_stays_open_in_last_minute_and_post_end_grace_then_closes_after_grace()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        var registration = await RegistrationAsync(AwsEvent, isolated);
        var scanUrl = $"/Attendance/Scan/{registration.EventId}";
        using var organizer = isolated.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        async Task SetWindowAsync(TimeSpan startOffset, TimeSpan endOffset)
        {
            using var scope = isolated.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var evt = await db.Events.SingleAsync(e => e.EventId == registration.EventId);
            var now = DateTime.UtcNow;
            evt.StartDateUtc = now + startOffset;
            evt.EndDateUtc = now + endOffset;
            await db.SaveChangesAsync();
        }

        async Task ResetRegistrationAsync()
        {
            using var scope = isolated.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var reg = await db.Registrations.SingleAsync(r => r.RegistrationId == registration.RegistrationId);
            reg.AttendanceStatus = AttendanceStatus.Pending;
            reg.CheckedInAtUtc = null;
            await db.SaveChangesAsync();
        }

        await SetWindowAsync(TimeSpan.FromHours(-1), TimeSpan.FromSeconds(30));
        using (
            var lastMinute = await organizer.PostFormAsync("/Attendance/CheckIn", CheckInFields(registration), scanUrl)
        )
        {
            Assert.That(lastMinute.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }
        Assert.That(
            (await RegistrationAsync(AwsEvent, isolated)).AttendanceStatus,
            Is.EqualTo(AttendanceStatus.Present)
        );

        await ResetRegistrationAsync();
        await SetWindowAsync(TimeSpan.FromHours(-2), TimeSpan.FromMinutes(-2));
        using (var grace = await organizer.PostFormAsync("/Attendance/CheckIn", CheckInFields(registration), scanUrl))
        {
            Assert.That(grace.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }
        Assert.That(
            (await RegistrationAsync(AwsEvent, isolated)).AttendanceStatus,
            Is.EqualTo(AttendanceStatus.Present)
        );

        await ResetRegistrationAsync();
        await SetWindowAsync(TimeSpan.FromHours(-2), TimeSpan.FromMinutes(-6));
        using (var ended = await organizer.PostFormAsync("/Attendance/CheckIn", CheckInFields(registration), scanUrl))
        {
            Assert.That(ended.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        }
        Assert.That(
            (await RegistrationAsync(AwsEvent, isolated)).AttendanceStatus,
            Is.EqualTo(AttendanceStatus.Pending)
        );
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
        Assert.That(html, Does.Contain("data-qr-scanner"));
        Assert.That(html, Does.Contain("data-scanner-disabled=\"true\""));
        Assert.That(html, Does.Contain("data-scanner-toggle"));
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
        Assert.That(earlyHtml, Does.Contain("data-qr-scanner"));
        Assert.That(earlyHtml, Does.Contain("data-scanner-disabled=\"true\""));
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

    [Test]
    public async Task New_registration_generates_six_character_unambiguous_token_and_renders_valid_ticket_qr()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        int workshopId;
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            workshopId = await db
                .Events.Where(e => e.Title == "Build with AI Workshop")
                .Select(e => e.EventId)
                .SingleAsync();
        }

        using var student = isolated.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        using var createResponse = await student.PostFormAsync(
            "/Registrations/Create",
            new Dictionary<string, string> { ["eventId"] = workshopId.ToString(CultureInfo.InvariantCulture) },
            tokenFromPage: $"/Events/Details/{workshopId}"
        );
        Assert.That(createResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        Registration created;
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            created = await db
                .Registrations.AsNoTracking()
                .SingleAsync(r => r.EventId == workshopId && r.User.Email == DemoDataSeeder.StudentEmail);
        }

        Assert.That(created.CheckInToken, Does.Match("^[A-HJKM-NP-Z2-9]{6}$"));

        using var ticketResponse = await student.GetAsync($"/Attendance/Ticket/{created.RegistrationId}");
        Assert.That(ticketResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await ticketResponse.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain($"<code>{created.CheckInToken}</code>"));
        Assert.That(WebUtility.HtmlDecode(html), Does.Contain("data:image/svg+xml;base64,"));
        Assert.That(TicketMatrixHash(html), Is.Not.Empty);
    }

    [Test]
    public async Task Json_check_in_returns_structured_payload_updates_counts_and_enforces_rules()
    {
        using var isolated = new CCIScoveryWebApplicationFactory();
        await ShiftEventIntoCheckInWindowAsync(isolated, AwsEvent);
        var registration = await RegistrationAsync(AwsEvent, isolated);
        var otherRegistration = await RegistrationAsync(DemoDataSeeder.FullEventTitle, isolated);

        using var secondStudent = isolated.CreateNoRedirectClient();
        using var registered = await secondStudent.PostFormAsync(
            "/Auth/Register",
            new Dictionary<string, string>
            {
                ["FullName"] = "Second Student",
                ["Email"] = "second.json.student@example.test",
                ["Password"] = "Valid@Pass1",
                ["ConfirmPassword"] = "Valid@Pass1",
                ["AcceptTerms"] = "true",
            },
            "/Auth/Register"
        );
        Assert.That(registered.IssuedAuthCookie(), Is.True);

        var secondToken = CheckInTokenGenerator.Generate();
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var studentUser = await db.Users.SingleAsync(u => u.Email == DemoDataSeeder.StudentEmail);
            studentUser.StudentNumber = "2023-00001-MN-0";
            var secondUser = await db.Users.SingleAsync(u => u.Email == "second.json.student@example.test");
            db.Registrations.Add(
                new Registration
                {
                    UserId = secondUser.Id,
                    EventId = registration.EventId,
                    Status = RegistrationStatus.Confirmed,
                    CheckInToken = secondToken,
                }
            );
            await db.SaveChangesAsync();
        }

        using var organizer = isolated.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var scanUrl = $"/Attendance/Scan/{registration.EventId}";
        var antiforgeryToken = await organizer.GetAntiforgeryTokenAsync(scanUrl);

        using var successResponse = await PostJsonCheckInAsync(
            organizer,
            registration.EventId,
            registration.CheckInToken,
            antiforgeryToken
        );
        Assert.That(successResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(successResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
        using (var json = JsonDocument.Parse(await successResponse.Content.ReadAsStringAsync()))
        {
            var root = json.RootElement;
            Assert.That(root.GetProperty("status").GetString(), Is.EqualTo("success"));
            Assert.That(root.GetProperty("message").GetString(), Is.EqualTo("Attendance recorded."));
            Assert.That(root.GetProperty("token").GetString(), Is.EqualTo(registration.CheckInToken));
            Assert.That(root.GetProperty("attendeeName").GetString(), Is.EqualTo("Demo Student"));
            Assert.That(root.GetProperty("studentNumber").GetString(), Is.EqualTo("2023-00001-MN-0"));
            Assert.That(root.GetProperty("confirmedCount").GetInt32(), Is.EqualTo(2));
            Assert.That(root.GetProperty("presentCount").GetInt32(), Is.EqualTo(1));
            Assert.That(root.GetProperty("remainingCount").GetInt32(), Is.EqualTo(1));
            Assert.That(root.GetProperty("percent").GetInt32(), Is.EqualTo(50));
        }

        Registration checkedIn;
        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            checkedIn = await db
                .Registrations.AsNoTracking()
                .SingleAsync(r => r.RegistrationId == registration.RegistrationId);
        }
        Assert.That(checkedIn.AttendanceStatus, Is.EqualTo(AttendanceStatus.Present));
        Assert.That(checkedIn.CheckedInAtUtc, Is.Not.Null);

        using var duplicateResponse = await PostJsonCheckInAsync(
            organizer,
            registration.EventId,
            registration.CheckInToken,
            antiforgeryToken
        );
        Assert.That(duplicateResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var json = JsonDocument.Parse(await duplicateResponse.Content.ReadAsStringAsync()))
        {
            var root = json.RootElement;
            var localCheckedIn = PhilippineTime.ToLocal(checkedIn.CheckedInAtUtc!.Value);
            var expectedLabel = $"{localCheckedIn.ToString("h:mm tt", CultureInfo.InvariantCulture)} PHT";
            Assert.That(root.GetProperty("status").GetString(), Is.EqualTo("duplicate"));
            Assert.That(
                root.GetProperty("message").GetString(),
                Is.EqualTo($"This registration is already checked in at {expectedLabel}.")
            );
            Assert.That(root.GetProperty("message").GetString(), Does.Contain("already checked in").IgnoreCase);
            Assert.That(root.GetProperty("token").GetString(), Is.EqualTo(registration.CheckInToken));
            Assert.That(root.GetProperty("attendeeName").GetString(), Is.EqualTo("Demo Student"));
            Assert.That(root.GetProperty("studentNumber").GetString(), Is.EqualTo("2023-00001-MN-0"));
            Assert.That(root.GetProperty("checkedInAtLabel").GetString(), Is.EqualTo(expectedLabel));
            Assert.That(root.GetProperty("confirmedCount").GetInt32(), Is.EqualTo(2));
            Assert.That(root.GetProperty("presentCount").GetInt32(), Is.EqualTo(1));
            Assert.That(root.GetProperty("remainingCount").GetInt32(), Is.EqualTo(1));
            Assert.That(root.GetProperty("percent").GetInt32(), Is.EqualTo(50));
        }

        using (var scope = isolated.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var afterDuplicate = await db
                .Registrations.AsNoTracking()
                .SingleAsync(r => r.RegistrationId == registration.RegistrationId);
            Assert.That(afterDuplicate.CheckedInAtUtc, Is.EqualTo(checkedIn.CheckedInAtUtc));
        }

        using var blankResponse = await PostJsonCheckInAsync(organizer, registration.EventId, "   ", antiforgeryToken);
        Assert.That(blankResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var json = JsonDocument.Parse(await blankResponse.Content.ReadAsStringAsync()))
        {
            var root = json.RootElement;
            Assert.That(root.GetProperty("status").GetString(), Is.EqualTo("error"));
            Assert.That(root.GetProperty("reason").GetString(), Is.EqualTo("invalid"));
            Assert.That(root.GetProperty("message").GetString(), Is.EqualTo("Enter a valid check-in token."));
            Assert.That(root.GetProperty("attendeeName").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(root.GetProperty("studentNumber").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(root.GetProperty("confirmedCount").GetInt32(), Is.EqualTo(2));
            Assert.That(root.GetProperty("presentCount").GetInt32(), Is.EqualTo(1));
        }

        using var unknownResponse = await PostJsonCheckInAsync(
            organizer,
            registration.EventId,
            "BADTOK",
            antiforgeryToken
        );
        Assert.That(unknownResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var json = JsonDocument.Parse(await unknownResponse.Content.ReadAsStringAsync()))
        {
            var root = json.RootElement;
            Assert.That(root.GetProperty("status").GetString(), Is.EqualTo("error"));
            Assert.That(root.GetProperty("reason").GetString(), Is.EqualTo("unknown"));
            Assert.That(
                root.GetProperty("message").GetString(),
                Does.Contain("does not match a confirmed registration")
            );
            Assert.That(root.GetProperty("confirmedCount").GetInt32(), Is.EqualTo(2));
            Assert.That(root.GetProperty("presentCount").GetInt32(), Is.EqualTo(1));
        }

        using var missingAntiforgery = await PostJsonCheckInAsync(
            organizer,
            registration.EventId,
            secondToken,
            antiforgeryToken: null
        );
        Assert.That(missingAntiforgery.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var wrongOrg = await PostJsonCheckInAsync(
            organizer,
            otherRegistration.EventId,
            otherRegistration.CheckInToken,
            antiforgeryToken
        );
        Assert.That(wrongOrg.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        await ShiftEventIntoCheckInWindowAsync(isolated, AwsEvent, startOffset: TimeSpan.FromHours(5));
        using var notYetOpen = await PostJsonCheckInAsync(
            organizer,
            registration.EventId,
            secondToken,
            antiforgeryToken
        );
        Assert.That(notYetOpen.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var json = JsonDocument.Parse(await notYetOpen.Content.ReadAsStringAsync()))
        {
            var root = json.RootElement;
            Assert.That(root.GetProperty("status").GetString(), Is.EqualTo("error"));
            Assert.That(root.GetProperty("message").GetString(), Does.Contain("Attendance check-in is not open yet."));
            Assert.That(root.GetProperty("confirmedCount").GetInt32(), Is.EqualTo(2));
            Assert.That(root.GetProperty("presentCount").GetInt32(), Is.EqualTo(1));
        }

        await ShiftEventIntoCheckInWindowAsync(isolated, AwsEvent, startOffset: TimeSpan.FromHours(-5));
        using var closed = await PostJsonCheckInAsync(organizer, registration.EventId, secondToken, antiforgeryToken);
        Assert.That(closed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var json = JsonDocument.Parse(await closed.Content.ReadAsStringAsync()))
        {
            var root = json.RootElement;
            Assert.That(root.GetProperty("status").GetString(), Is.EqualTo("error"));
            Assert.That(
                root.GetProperty("message").GetString(),
                Is.EqualTo("Attendance check-in is closed because this event has ended.")
            );
            Assert.That(root.GetProperty("confirmedCount").GetInt32(), Is.EqualTo(2));
            Assert.That(root.GetProperty("presentCount").GetInt32(), Is.EqualTo(1));
        }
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

    private static async Task<HttpResponseMessage> PostJsonCheckInAsync(
        HttpClient client,
        int eventId,
        string token,
        string? antiforgeryToken
    )
    {
        var fields = new Dictionary<string, string>
        {
            ["eventId"] = eventId.ToString(CultureInfo.InvariantCulture),
            ["token"] = token,
        };
        if (antiforgeryToken is not null)
        {
            fields["__RequestVerificationToken"] = antiforgeryToken;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "/Attendance/CheckIn")
        {
            Content = new FormUrlEncodedContent(fields),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return await client.SendAsync(request);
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
