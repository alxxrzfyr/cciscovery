using System.Net;
using System.Net.Http.Headers;
using System.Text;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

public sealed class OrganizationRegistrationAndFeedTests
{
    private static readonly byte[] ValidPngBytes = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="
    );

    [Fact]
    public async Task Public_organization_registration_creates_pending_org_with_logo_and_unified_login_works()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();

        using var getPage = await client.GetAsync("/Auth/RegisterOrganization");
        Assert.Equal(HttpStatusCode.OK, getPage.StatusCode);

        const string orgName = "PUP Robotics Guild";
        const string rawShortCode = "  robo  ";
        const string bio = "Student robotics and embedded systems community inside CCIS.";
        const string email = "robotics@cciscovery.local";
        const string password = "OrgSignup@2026!";

        using var response = await PostOrganizationRegistrationAsync(
            client,
            RegistrationFields(orgName, rawShortCode, bio, email, password),
            ("logo.png", "image/png", ValidPngBytes)
        );

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Organizations/Manage", response.Headers.Location!.OriginalString);
        Assert.True(response.IssuedAuthCookie());

        int orgId;
        int userId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var org = await db.Organizations.AsNoTracking().SingleAsync(o => o.ShortCode == "ROBO");
            Assert.Equal(orgName, org.Name);
            Assert.Equal(bio, org.Description);
            Assert.Equal(email, org.ContactEmail);
            Assert.Equal(OrganizationStatus.Pending, org.Status);
            orgId = org.OrganizationId;

            var user = await db.Users.AsNoTracking().SingleAsync(u => u.Email == email);
            Assert.Equal(orgName, user.FullName);
            Assert.Equal(orgId, user.OrganizationId);
            userId = user.Id;

            var role = await db
                .UserRoles.Where(ur => ur.UserId == userId)
                .Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name!)
                .SingleAsync();
            Assert.Equal(AppRoles.Organization, role);

            var images = scope.ServiceProvider.GetRequiredService<ProfileImages>();
            Assert.True(images.Organization(orgId).Exists);
        }

        // Pending organization cannot submit events for approval yet.
        var draftId = await AddEventAsync(
            factory,
            orgId,
            userId,
            "Robotics Orientation Draft",
            EventStatus.Draft,
            DateTime.UtcNow.AddDays(10),
            2
        );
        using var submitResponse = await client.PostFormAsync(
            $"/Organizations/Events/Submit/{draftId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Organizations/Manage"
        );
        Assert.Equal(HttpStatusCode.Redirect, submitResponse.StatusCode);
        Assert.Equal(EventStatus.Draft, await EventStatusByIdAsync(factory, draftId));

        // Unified /Auth/Login works for the newly registered organization account.
        using var freshClient = factory.CreateNoRedirectClient();
        using var loginResponse = await freshClient.LoginAsync(email, password);
        Assert.Equal(HttpStatusCode.Redirect, loginResponse.StatusCode);
        Assert.True(loginResponse.IssuedAuthCookie());

        using var manageResponse = await freshClient.GetAsync("/Organizations/Manage");
        Assert.Equal(HttpStatusCode.OK, manageResponse.StatusCode);
        var manageHtml = await manageResponse.Content.ReadAsStringAsync();
        Assert.Contains(orgName, manageHtml);
    }

    [Fact]
    public async Task Organization_registration_rejects_duplicate_short_code_duplicate_email_and_invalid_logo_without_orphans()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var initialOrgCount = await OrganizationCountAsync(factory);
        var initialUserCount = await UserCountAsync(factory);
        const string validPassword = "OrgSignup@2026!";

        using (var client = factory.CreateNoRedirectClient())
        {
            using var dupShortCode = await PostOrganizationRegistrationAsync(
                client,
                RegistrationFields(
                    "Duplicate Short Code Org",
                    "awscc",
                    "Attempt to reuse an existing short code.",
                    "dup-code@cciscovery.local",
                    validPassword
                )
            );
            Assert.Equal(HttpStatusCode.OK, dupShortCode.StatusCode);
            var html = await dupShortCode.Content.ReadAsStringAsync();
            Assert.Contains("Short code is already in use.", html);
            Assert.False(dupShortCode.IssuedAuthCookie());
        }

        using (var client = factory.CreateNoRedirectClient())
        {
            using var dupEmail = await PostOrganizationRegistrationAsync(
                client,
                RegistrationFields(
                    "Duplicate Email Org",
                    "DUPE",
                    "Attempt to reuse an already registered email address.",
                    DemoDataSeeder.StudentEmail,
                    validPassword
                )
            );
            Assert.Equal(HttpStatusCode.OK, dupEmail.StatusCode);
            var html = await dupEmail.Content.ReadAsStringAsync();
            Assert.Contains("validation-summary-errors", html);
            Assert.False(dupEmail.IssuedAuthCookie());
        }

        using (var client = factory.CreateNoRedirectClient())
        {
            var mismatchFields = RegistrationFields(
                "Password Mismatch Org",
                "MISM",
                "Attempt to register with mismatched passwords.",
                "mismatch-org@cciscovery.local",
                validPassword
            );
            mismatchFields["ConfirmPassword"] = "Different@2026!";

            using var mismatch = await PostOrganizationRegistrationAsync(client, mismatchFields);
            Assert.Equal(HttpStatusCode.OK, mismatch.StatusCode);
            var html = await mismatch.Content.ReadAsStringAsync();
            Assert.Contains("The passwords do not match.", html);
            Assert.False(mismatch.IssuedAuthCookie());
        }

        using (var client = factory.CreateNoRedirectClient())
        {
            using var bogusLogo = await PostOrganizationRegistrationAsync(
                client,
                RegistrationFields(
                    "Bogus Logo Org",
                    "BOGUS",
                    "Attempt to register with invalid PNG logo bytes.",
                    "bogus-logo@cciscovery.local",
                    validPassword
                ),
                ("spoofed.png", "image/png", Encoding.UTF8.GetBytes("MZ this is definitely not a PNG"))
            );
            Assert.Equal(HttpStatusCode.OK, bogusLogo.StatusCode);
            var html = await bogusLogo.Content.ReadAsStringAsync();
            Assert.Contains("field-validation-error", html);
            Assert.False(bogusLogo.IssuedAuthCookie());
        }

        using (var client = factory.CreateNoRedirectClient())
        {
            using var emptyFields = await PostOrganizationRegistrationAsync(
                client,
                new Dictionary<string, string>
                {
                    ["OrganizationName"] = string.Empty,
                    ["ShortCode"] = string.Empty,
                    ["Bio"] = string.Empty,
                    ["Email"] = string.Empty,
                    ["Password"] = string.Empty,
                    ["ConfirmPassword"] = string.Empty,
                },
                ("empty.png", "image/png", [])
            );
            Assert.Equal(HttpStatusCode.OK, emptyFields.StatusCode);
            var html = await emptyFields.Content.ReadAsStringAsync();
            Assert.Contains("field-validation-error", html);
            Assert.False(emptyFields.IssuedAuthCookie());
        }

        Assert.Equal(initialOrgCount, await OrganizationCountAsync(factory));
        Assert.Equal(initialUserCount, await UserCountAsync(factory));
    }

    [Fact]
    public async Task Organization_registration_clamps_user_full_name_to_120_chars_for_long_org_names()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();

        var longOrgName = new string('A', 135);
        const string email = "long-org-name@cciscovery.local";

        using var response = await PostOrganizationRegistrationAsync(
            client,
            RegistrationFields(
                longOrgName,
                "LONGORG",
                "Organization with a 135-character name to verify ApplicationUser.FullName clamping.",
                email,
                "LongOrg@2026!"
            )
        );
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var org = await db.Organizations.AsNoTracking().SingleAsync(o => o.ShortCode == "LONGORG");
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Email == email);

        Assert.Equal(longOrgName, org.Name);
        Assert.Equal(120, user.FullName.Length);
        Assert.Equal(longOrgName[..120], user.FullName);
    }

    [Fact]
    public async Task Admin_verifies_pending_registered_org_making_profile_and_logo_public()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var registrant = factory.CreateNoRedirectClient();

        const string orgName = "CCIS Data Science Society";
        const string bio = "Applied analytics, machine learning, and data visualization community.";

        using var registerResponse = await PostOrganizationRegistrationAsync(
            registrant,
            RegistrationFields(orgName, "DSS", bio, "dss@cciscovery.local", "DataSci@2026!"),
            ("dss-logo.png", "image/png", ValidPngBytes)
        );
        Assert.Equal(HttpStatusCode.Redirect, registerResponse.StatusCode);

        var orgId = await OrganizationIdByShortCodeAsync(factory, "DSS");

        using var visitor = factory.CreateNoRedirectClient();
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/Organizations/{orgId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/Organizations/{orgId}/Logo")).StatusCode);

        using var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        using var verifyResponse = await admin.PostFormAsync(
            $"/Admin/Organizations/Verify/{orgId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Organizations"
        );
        Assert.Equal(HttpStatusCode.Redirect, verifyResponse.StatusCode);

        using var profileResponse = await visitor.GetAsync($"/Organizations/{orgId}");
        Assert.Equal(HttpStatusCode.OK, profileResponse.StatusCode);
        var profileHtml = await profileResponse.Content.ReadAsStringAsync();
        Assert.Contains(orgName, profileHtml);
        Assert.Contains(bio, profileHtml);
        Assert.Contains("No events yet", profileHtml);

        using var logoResponse = await visitor.GetAsync($"/Organizations/{orgId}/Logo");
        Assert.Equal(HttpStatusCode.OK, logoResponse.StatusCode);
        Assert.Equal("image/png", logoResponse.Content.Headers.ContentType?.MediaType);
        Assert.Equal(ValidPngBytes, await logoResponse.Content.ReadAsByteArrayAsync());
        Assert.NotNull(logoResponse.Headers.ETag);

        using var conditionalLogoRequest = new HttpRequestMessage(HttpMethod.Get, $"/Organizations/{orgId}/Logo");
        conditionalLogoRequest.Headers.IfNoneMatch.Add(logoResponse.Headers.ETag!);
        using var conditionalLogoResponse = await visitor.SendAsync(conditionalLogoRequest);
        Assert.Equal(HttpStatusCode.NotModified, conditionalLogoResponse.StatusCode);
    }

    [Fact]
    public async Task Public_organization_feed_shows_approved_upcoming_and_past_events_and_hides_unapproved_or_unverified()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var verifiedId = await OrganizationIdByShortCodeAsync(factory, "AWSCC");
        var pendingId = await OrganizationIdByShortCodeAsync(factory, "CNCP");
        var organizerUserId = await UserIdByEmailAsync(factory, DemoDataSeeder.OrganizerEmail);
        var now = DateTime.UtcNow;

        const string upcomingApprovedTitle = "Feed Upcoming Approved Showcase";
        const string pastApprovedTitle = "Feed Past Approved Retrospective";
        const string draftTitle = "Feed Hidden Draft Event";
        const string pendingTitle = "Feed Hidden Pending Event";
        const string rejectedTitle = "Feed Hidden Rejected Event";

        await AddEventAsync(
            factory,
            verifiedId,
            organizerUserId,
            upcomingApprovedTitle,
            EventStatus.Approved,
            now.AddDays(12),
            2
        );
        await AddEventAsync(
            factory,
            verifiedId,
            organizerUserId,
            pastApprovedTitle,
            EventStatus.Approved,
            now.AddDays(-12),
            2
        );
        await AddEventAsync(factory, verifiedId, organizerUserId, draftTitle, EventStatus.Draft, now.AddDays(5), 2);
        await AddEventAsync(
            factory,
            verifiedId,
            organizerUserId,
            pendingTitle,
            EventStatus.PendingApproval,
            now.AddDays(6),
            2
        );
        await AddEventAsync(
            factory,
            verifiedId,
            organizerUserId,
            rejectedTitle,
            EventStatus.Rejected,
            now.AddDays(7),
            2
        );

        int suspendedId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var suspended = new Organization
            {
                Name = "Suspended Campus Club",
                ShortCode = "SUSP",
                Description = "Suspended organization that must never appear publicly.",
                Status = OrganizationStatus.Suspended,
            };
            db.Organizations.Add(suspended);
            await db.SaveChangesAsync();
            suspendedId = suspended.OrganizationId;
        }

        using var visitor = factory.CreateNoRedirectClient();

        using var allResponse = await visitor.GetAsync($"/Organizations/{verifiedId}");
        Assert.Equal(HttpStatusCode.OK, allResponse.StatusCode);
        var allHtml = await allResponse.Content.ReadAsStringAsync();
        Assert.Contains(upcomingApprovedTitle, allHtml);
        Assert.Contains(pastApprovedTitle, allHtml);
        Assert.DoesNotContain(draftTitle, allHtml);
        Assert.DoesNotContain(pendingTitle, allHtml);
        Assert.DoesNotContain(rejectedTitle, allHtml);

        using var upcomingResponse = await visitor.GetAsync($"/Organizations/{verifiedId}?scope=upcoming");
        Assert.Equal(HttpStatusCode.OK, upcomingResponse.StatusCode);
        var upcomingHtml = await upcomingResponse.Content.ReadAsStringAsync();
        Assert.Contains(upcomingApprovedTitle, upcomingHtml);
        Assert.DoesNotContain(pastApprovedTitle, upcomingHtml);
        Assert.DoesNotContain(draftTitle, upcomingHtml);
        Assert.DoesNotContain(pendingTitle, upcomingHtml);
        Assert.DoesNotContain(rejectedTitle, upcomingHtml);

        using var pastResponse = await visitor.GetAsync($"/Organizations/{verifiedId}?scope=past");
        Assert.Equal(HttpStatusCode.OK, pastResponse.StatusCode);
        var pastHtml = await pastResponse.Content.ReadAsStringAsync();
        Assert.Contains(pastApprovedTitle, pastHtml);
        Assert.DoesNotContain(upcomingApprovedTitle, pastHtml);
        Assert.DoesNotContain(draftTitle, pastHtml);
        Assert.DoesNotContain(pendingTitle, pastHtml);
        Assert.DoesNotContain(rejectedTitle, pastHtml);

        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/Organizations/{pendingId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/Organizations/{pendingId}/Logo")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/Organizations/{suspendedId}")).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await visitor.GetAsync($"/Organizations/{suspendedId}/Logo")).StatusCode
        );
    }

    [Fact]
    public async Task Pending_org_sees_under_review_screen_with_stepper_and_unlocks_full_workspace_when_verified()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var registrant = factory.CreateNoRedirectClient();
        using var admin = factory.CreateNoRedirectClient();

        const string orgName = "PUP Systems Circle";
        const string bio = "Systems engineering, Linux, and distributed computing guild inside CCIS.";

        using var registerResponse = await PostOrganizationRegistrationAsync(
            registrant,
            RegistrationFields(orgName, "SYSC", bio, "sysc@cciscovery.local", "Systems@2026!")
        );
        Assert.Equal(HttpStatusCode.Redirect, registerResponse.StatusCode);

        var orgId = await OrganizationIdByShortCodeAsync(factory, "SYSC");

        // Newly registered pending organization lands on the dedicated Pending Administrator Approval screen.
        using var pendingManageResponse = await registrant.GetAsync("/Organizations/Manage");
        Assert.Equal(HttpStatusCode.OK, pendingManageResponse.StatusCode);
        var pendingHtml = await pendingManageResponse.Content.ReadAsStringAsync();
        Assert.Contains("Your organization is under review", pendingHtml, StringComparison.Ordinal);
        Assert.Contains("Pending administrator approval", pendingHtml, StringComparison.Ordinal);
        Assert.Contains("Application submitted", pendingHtml, StringComparison.Ordinal);
        Assert.Contains("Administrator review", pendingHtml, StringComparison.Ordinal);
        Assert.Contains(orgName, pendingHtml, StringComparison.Ordinal);
        Assert.DoesNotContain("View public page", pendingHtml, StringComparison.Ordinal);

        // Once Admin verifies, /Organizations/Manage unlocks the full Organizer workspace with "View public page".
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        using var verifyResponse = await admin.PostFormAsync(
            $"/Admin/Organizations/Verify/{orgId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Organizations"
        );
        Assert.Equal(HttpStatusCode.Redirect, verifyResponse.StatusCode);

        using var verifiedManageResponse = await registrant.GetAsync("/Organizations/Manage");
        Assert.Equal(HttpStatusCode.OK, verifiedManageResponse.StatusCode);
        var verifiedHtml = await verifiedManageResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Your organization is under review", verifiedHtml, StringComparison.Ordinal);
        Assert.Contains("View public page", verifiedHtml, StringComparison.Ordinal);
        Assert.Contains($"/Organizations/{orgId}", verifiedHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Registration_pages_render_student_and_organization_account_type_switcher()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();

        using var studentRegisterResponse = await client.GetAsync("/Auth/Register");
        Assert.Equal(HttpStatusCode.OK, studentRegisterResponse.StatusCode);
        var studentHtml = await studentRegisterResponse.Content.ReadAsStringAsync();
        Assert.Contains("cci-auth-switch", studentHtml, StringComparison.Ordinal);
        Assert.Contains("/Auth/RegisterOrganization", studentHtml, StringComparison.Ordinal);
        Assert.Contains("Student", studentHtml, StringComparison.Ordinal);
        Assert.Contains("Organization", studentHtml, StringComparison.Ordinal);

        using var orgRegisterResponse = await client.GetAsync("/Auth/RegisterOrganization");
        Assert.Equal(HttpStatusCode.OK, orgRegisterResponse.StatusCode);
        var orgHtml = await orgRegisterResponse.Content.ReadAsStringAsync();
        Assert.Contains("cci-auth-switch", orgHtml, StringComparison.Ordinal);
        Assert.Contains("/Auth/Register", orgHtml, StringComparison.Ordinal);
        Assert.Contains("data-auth-wizard", orgHtml, StringComparison.Ordinal);
        Assert.Contains("Student", orgHtml, StringComparison.Ordinal);
        Assert.Contains("Organization", orgHtml, StringComparison.Ordinal);
    }

    private static Dictionary<string, string> RegistrationFields(
        string organizationName,
        string shortCode,
        string bio,
        string email,
        string password
    ) =>
        new()
        {
            ["OrganizationName"] = organizationName,
            ["ShortCode"] = shortCode,
            ["Bio"] = bio,
            ["Email"] = email,
            ["Password"] = password,
            ["ConfirmPassword"] = password,
            ["AcceptTerms"] = "true",
        };

    private static async Task<HttpResponseMessage> PostOrganizationRegistrationAsync(
        HttpClient client,
        IDictionary<string, string> fields,
        (string FileName, string ContentType, byte[] Bytes)? logo = null
    )
    {
        var token = await client.GetAntiforgeryTokenAsync("/Auth/RegisterOrganization");
        using var content = new MultipartFormDataContent();
        foreach (var (key, value) in fields)
        {
            content.Add(new StringContent(value), key);
        }

        content.Add(new StringContent(token), "__RequestVerificationToken");
        if (logo is { } file)
        {
            var part = new ByteArrayContent(file.Bytes);
            part.Headers.ContentType = new MediaTypeHeaderValue(file.ContentType);
            content.Add(part, "LogoFile", file.FileName);
        }

        return await client.PostAsync("/Auth/RegisterOrganization", content);
    }

    private static async Task<int> OrganizationIdByShortCodeAsync(
        CCIScoveryWebApplicationFactory factory,
        string shortCode
    )
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db
            .Organizations.AsNoTracking()
            .Where(o => o.ShortCode == shortCode)
            .Select(o => o.OrganizationId)
            .SingleAsync();
    }

    private static async Task<int> UserIdByEmailAsync(CCIScoveryWebApplicationFactory factory, string email)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users.AsNoTracking().Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
    }

    private static async Task<int> OrganizationCountAsync(CCIScoveryWebApplicationFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Organizations.AsNoTracking().CountAsync();
    }

    private static async Task<int> UserCountAsync(CCIScoveryWebApplicationFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users.AsNoTracking().CountAsync();
    }

    private static async Task<EventStatus> EventStatusByIdAsync(CCIScoveryWebApplicationFactory factory, int eventId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Events.AsNoTracking().Where(e => e.EventId == eventId).Select(e => e.Status).SingleAsync();
    }

    private static async Task<int> AddEventAsync(
        CCIScoveryWebApplicationFactory factory,
        int organizationId,
        int createdByUserId,
        string title,
        EventStatus status,
        DateTime startUtc,
        int durationHours
    )
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var evt = new Event
        {
            OrganizationId = organizationId,
            CreatedByUserId = createdByUserId,
            Title = title,
            Description = "Event created for organization registration and public feed integration testing.",
            Category = EventCategory.Workshop,
            EventType = EventType.OnSite,
            StartDateUtc = startUtc,
            EndDateUtc = startUtc.AddHours(durationHours),
            RegistrationDeadlineUtc = startUtc.AddDays(-1),
            Venue = "PUP CCIS Lab 1",
            Capacity = 30,
            Status = status,
        };
        db.Events.Add(evt);
        await db.SaveChangesAsync();
        return evt.EventId;
    }
}
