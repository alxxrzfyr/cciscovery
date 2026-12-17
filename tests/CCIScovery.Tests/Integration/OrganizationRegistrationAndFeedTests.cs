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

[TestFixture]
public sealed class OrganizationRegistrationAndFeedTests
{
    private static readonly byte[] ValidPngBytes = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="
    );

    [Test]
    public async Task Public_organization_registration_creates_pending_org_with_logo_and_unified_login_works()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();

        using var getPage = await client.GetAsync("/Auth/RegisterOrganization");
        Assert.That(getPage.StatusCode, Is.EqualTo(HttpStatusCode.OK));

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

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Does.Contain("/Organizations/Manage"));
        Assert.That(response.IssuedAuthCookie(), Is.True);

        int orgId;
        int userId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var org = await db.Organizations.AsNoTracking().SingleAsync(o => o.ShortCode == "ROBO");
            Assert.That(org.Name, Is.EqualTo(orgName));
            Assert.That(org.Description, Is.EqualTo(bio));
            Assert.That(org.ContactEmail, Is.EqualTo(email));
            Assert.That(org.Status, Is.EqualTo(OrganizationStatus.Pending));
            orgId = org.OrganizationId;

            var user = await db.Users.AsNoTracking().SingleAsync(u => u.Email == email);
            Assert.That(user.FullName, Is.EqualTo(orgName));
            Assert.That(user.OrganizationId, Is.EqualTo(orgId));
            userId = user.Id;

            var role = await db
                .UserRoles.Where(ur => ur.UserId == userId)
                .Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name!)
                .SingleAsync();
            Assert.That(role, Is.EqualTo(AppRoles.Organization));

            var images = scope.ServiceProvider.GetRequiredService<ProfileImages>();
            Assert.That(images.Organization(orgId).Exists, Is.True);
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
        Assert.That(submitResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await EventStatusByIdAsync(factory, draftId), Is.EqualTo(EventStatus.Draft));

        // Unified /Auth/Login works for the newly registered organization account.
        using var freshClient = factory.CreateNoRedirectClient();
        using var loginResponse = await freshClient.LoginAsync(email, password);
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(loginResponse.IssuedAuthCookie(), Is.True);

        using var manageResponse = await freshClient.GetAsync("/Organizations/Manage");
        Assert.That(manageResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var manageHtml = await manageResponse.Content.ReadAsStringAsync();
        Assert.That(manageHtml, Does.Contain(orgName));
    }

    [Test]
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
            Assert.That(dupShortCode.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var html = await dupShortCode.Content.ReadAsStringAsync();
            Assert.That(html, Does.Contain("Short code is already in use."));
            Assert.That(dupShortCode.IssuedAuthCookie(), Is.False);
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
            Assert.That(dupEmail.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var html = await dupEmail.Content.ReadAsStringAsync();
            Assert.That(html, Does.Contain("validation-summary-errors"));
            Assert.That(dupEmail.IssuedAuthCookie(), Is.False);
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
            Assert.That(mismatch.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var html = await mismatch.Content.ReadAsStringAsync();
            Assert.That(html, Does.Contain("The passwords do not match."));
            Assert.That(mismatch.IssuedAuthCookie(), Is.False);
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
            Assert.That(bogusLogo.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var html = await bogusLogo.Content.ReadAsStringAsync();
            Assert.That(html, Does.Contain("field-validation-error"));
            Assert.That(bogusLogo.IssuedAuthCookie(), Is.False);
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
            Assert.That(emptyFields.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var html = await emptyFields.Content.ReadAsStringAsync();
            Assert.That(html, Does.Contain("field-validation-error"));
            Assert.That(emptyFields.IssuedAuthCookie(), Is.False);
        }

        Assert.That(await OrganizationCountAsync(factory), Is.EqualTo(initialOrgCount));
        Assert.That(await UserCountAsync(factory), Is.EqualTo(initialUserCount));
    }

    [Test]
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
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var org = await db.Organizations.AsNoTracking().SingleAsync(o => o.ShortCode == "LONGORG");
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Email == email);

        Assert.That(org.Name, Is.EqualTo(longOrgName));
        Assert.That(user.FullName.Length, Is.EqualTo(120));
        Assert.That(user.FullName, Is.EqualTo(longOrgName[..120]));
    }

    [Test]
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
        Assert.That(registerResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        var orgId = await OrganizationIdByShortCodeAsync(factory, "DSS");

        using var visitor = factory.CreateNoRedirectClient();
        Assert.That(
            (await visitor.GetAsync($"/Organizations/{orgId}")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound)
        );
        Assert.That(
            (await visitor.GetAsync($"/Organizations/{orgId}/Logo")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound)
        );

        using var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        using var verifyResponse = await admin.PostFormAsync(
            $"/Admin/Organizations/Verify/{orgId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Organizations"
        );
        Assert.That(verifyResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        using var profileResponse = await visitor.GetAsync($"/Organizations/{orgId}");
        Assert.That(profileResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var profileHtml = await profileResponse.Content.ReadAsStringAsync();
        Assert.That(profileHtml, Does.Contain(orgName));
        Assert.That(profileHtml, Does.Contain(bio));
        Assert.That(profileHtml, Does.Contain("No events yet"));

        using var logoResponse = await visitor.GetAsync($"/Organizations/{orgId}/Logo");
        Assert.That(logoResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(logoResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("image/png"));
        Assert.That(await logoResponse.Content.ReadAsByteArrayAsync(), Is.EqualTo(ValidPngBytes));
        Assert.That(logoResponse.Headers.ETag, Is.Not.Null);

        using var conditionalLogoRequest = new HttpRequestMessage(HttpMethod.Get, $"/Organizations/{orgId}/Logo");
        conditionalLogoRequest.Headers.IfNoneMatch.Add(logoResponse.Headers.ETag!);
        using var conditionalLogoResponse = await visitor.SendAsync(conditionalLogoRequest);
        Assert.That(conditionalLogoResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotModified));
    }

    [Test]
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
        Assert.That(allResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var allHtml = await allResponse.Content.ReadAsStringAsync();
        Assert.That(allHtml, Does.Contain(upcomingApprovedTitle));
        Assert.That(allHtml, Does.Contain(pastApprovedTitle));
        Assert.That(allHtml, Does.Not.Contain(draftTitle));
        Assert.That(allHtml, Does.Not.Contain(pendingTitle));
        Assert.That(allHtml, Does.Not.Contain(rejectedTitle));

        using var upcomingResponse = await visitor.GetAsync($"/Organizations/{verifiedId}?scope=upcoming");
        Assert.That(upcomingResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var upcomingHtml = await upcomingResponse.Content.ReadAsStringAsync();
        Assert.That(upcomingHtml, Does.Contain(upcomingApprovedTitle));
        Assert.That(upcomingHtml, Does.Not.Contain(pastApprovedTitle));
        Assert.That(upcomingHtml, Does.Not.Contain(draftTitle));
        Assert.That(upcomingHtml, Does.Not.Contain(pendingTitle));
        Assert.That(upcomingHtml, Does.Not.Contain(rejectedTitle));

        using var pastResponse = await visitor.GetAsync($"/Organizations/{verifiedId}?scope=past");
        Assert.That(pastResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var pastHtml = await pastResponse.Content.ReadAsStringAsync();
        Assert.That(pastHtml, Does.Contain(pastApprovedTitle));
        Assert.That(pastHtml, Does.Not.Contain(upcomingApprovedTitle));
        Assert.That(pastHtml, Does.Not.Contain(draftTitle));
        Assert.That(pastHtml, Does.Not.Contain(pendingTitle));
        Assert.That(pastHtml, Does.Not.Contain(rejectedTitle));

        Assert.That(
            (await visitor.GetAsync($"/Organizations/{pendingId}")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound)
        );
        Assert.That(
            (await visitor.GetAsync($"/Organizations/{pendingId}/Logo")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound)
        );
        Assert.That(
            (await visitor.GetAsync($"/Organizations/{suspendedId}")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound)
        );
        Assert.That(
            (await visitor.GetAsync($"/Organizations/{suspendedId}/Logo")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound)
        );
    }

    [Test]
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
        Assert.That(registerResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        var orgId = await OrganizationIdByShortCodeAsync(factory, "SYSC");

        // Newly registered pending organization lands on the dedicated Pending Administrator Approval screen.
        using var pendingManageResponse = await registrant.GetAsync("/Organizations/Manage");
        Assert.That(pendingManageResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var pendingHtml = await pendingManageResponse.Content.ReadAsStringAsync();
        Assert.That(pendingHtml, Does.Contain("Your organization is under review"));
        Assert.That(pendingHtml, Does.Contain("Pending administrator approval"));
        Assert.That(pendingHtml, Does.Contain("Application submitted"));
        Assert.That(pendingHtml, Does.Contain("Administrator review"));
        Assert.That(pendingHtml, Does.Contain(orgName));
        Assert.That(pendingHtml, Does.Not.Contain("View public page"));

        // Once Admin verifies, /Organizations/Manage unlocks the full Organizer workspace with "View public page".
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        using var verifyResponse = await admin.PostFormAsync(
            $"/Admin/Organizations/Verify/{orgId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Organizations"
        );
        Assert.That(verifyResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        using var verifiedManageResponse = await registrant.GetAsync("/Organizations/Manage");
        Assert.That(verifiedManageResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var verifiedHtml = await verifiedManageResponse.Content.ReadAsStringAsync();
        Assert.That(verifiedHtml, Does.Not.Contain("Your organization is under review"));
        Assert.That(verifiedHtml, Does.Contain("View public page"));
        Assert.That(verifiedHtml, Does.Contain($"/Organizations/{orgId}"));
    }

    [Test]
    public async Task Registration_pages_render_student_and_organization_account_type_switcher()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();

        using var studentRegisterResponse = await client.GetAsync("/Auth/Register");
        Assert.That(studentRegisterResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var studentHtml = await studentRegisterResponse.Content.ReadAsStringAsync();
        Assert.That(studentHtml, Does.Contain("cci-auth-switch"));
        Assert.That(studentHtml, Does.Contain("/Auth/RegisterOrganization"));
        Assert.That(studentHtml, Does.Contain("Student"));
        Assert.That(studentHtml, Does.Contain("Organization"));

        using var orgRegisterResponse = await client.GetAsync("/Auth/RegisterOrganization");
        Assert.That(orgRegisterResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var orgHtml = await orgRegisterResponse.Content.ReadAsStringAsync();
        Assert.That(orgHtml, Does.Contain("cci-auth-switch"));
        Assert.That(orgHtml, Does.Contain("/Auth/Register"));
        Assert.That(orgHtml, Does.Contain("data-auth-wizard"));
        Assert.That(orgHtml, Does.Contain("Student"));
        Assert.That(orgHtml, Does.Contain("Organization"));
    }

    [Test]
    public async Task Organizations_can_always_login_across_pending_verified_suspended_and_unlinked_states()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        const string orgEmail = "  LifecycleOrg@cciscovery.local  ";
        const string trimmedEmail = "LifecycleOrg@cciscovery.local";
        const string orgPass = "OrgLifecycle@2026!";

        using var regClient = factory.CreateNoRedirectClient();
        using var regResp = await PostOrganizationRegistrationAsync(
            regClient,
            RegistrationFields(
                "Lifecycle Login Org",
                "LIFE",
                "Testing login across Pending, Verified, Suspended, Restored, and Unlinked states.",
                orgEmail,
                orgPass
            ),
            ("life-logo.png", "image/png", ValidPngBytes)
        );
        Assert.That(regResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        var orgId = await OrganizationIdByShortCodeAsync(factory, "LIFE");

        // Logout within 2-minute revocation window, then log back in as Pending org (even with ReturnUrl=/Organizations/{orgId}).
        using var logoutResp = await regClient.PostFormAsync(
            "/Auth/Logout",
            new Dictionary<string, string>(),
            "/Organizations/Manage"
        );
        Assert.That(logoutResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        using var pendingClient = factory.CreateNoRedirectClient();
        var loginToken = await pendingClient.GetAntiforgeryTokenAsync(
            $"/Auth/Login?returnUrl={Uri.EscapeDataString($"/Organizations/{orgId}")}"
        );
        using var pendingLogin = await pendingClient.PostAsync(
            "/Auth/Login",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["Email"] = $"  {trimmedEmail.ToUpperInvariant()}  ",
                    ["Password"] = orgPass,
                    ["ReturnUrl"] = $"/Organizations/{orgId}",
                    ["__RequestVerificationToken"] = loginToken,
                }
            )
        );
        Assert.That(pendingLogin.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(pendingLogin.Headers.Location!.OriginalString, Is.EqualTo("/Organizations/Manage"));
        Assert.That(pendingLogin.IssuedAuthCookie(), Is.True);

        var pendingManageHtml = await pendingClient.GetStringAsync("/Organizations/Manage");
        Assert.That(pendingManageHtml, Does.Contain("Your organization is under review"));
        Assert.That(pendingManageHtml, Does.Not.Contain("/Organizations/Events/Create"));

        // Admin verifies -> organization can still log in and sees verified workspace.
        using var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        using var verifyResp = await admin.PostFormAsync(
            $"/Admin/Organizations/Verify/{orgId}",
            new Dictionary<string, string>(),
            "/Admin/Organizations"
        );
        Assert.That(verifyResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));

        using var verifiedClient = factory.CreateNoRedirectClient();
        using var verifiedLogin = await verifiedClient.LoginAsync(trimmedEmail, orgPass);
        Assert.That(verifiedLogin.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(verifiedLogin.IssuedAuthCookie(), Is.True);
        var verifiedManageHtml = await verifiedClient.GetStringAsync("/Organizations/Manage");
        Assert.That(verifiedManageHtml, Does.Contain("View public page"));

        // Mark Suspended -> organization can STILL log in, sees suspended panel, GET /Organizations/Logo works (200), POST /Organizations/Logo blocked.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var org = await db.Organizations.SingleAsync(o => o.OrganizationId == orgId);
            org.Status = OrganizationStatus.Suspended;
            await db.SaveChangesAsync();
        }

        using var suspendedClient = factory.CreateNoRedirectClient();
        using var suspendedLogin = await suspendedClient.LoginAsync(trimmedEmail, orgPass);
        Assert.That(suspendedLogin.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(suspendedLogin.IssuedAuthCookie(), Is.True);
        var suspendedHtml = await suspendedClient.GetStringAsync("/Organizations/Manage");
        Assert.That(suspendedHtml, Does.Contain("This organization is not active"));
        Assert.That(suspendedHtml, Does.Not.Contain("/Organizations/Logo"));
        Assert.That(
            (await suspendedClient.GetAsync("/Organizations/Logo")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound)
        );

        using var logoPost = await suspendedClient.PostFormAsync(
            "/Organizations/Logo",
            new Dictionary<string, string> { ["remove"] = "true" },
            tokenFromPage: "/Organizations/Manage"
        );
        Assert.That(logoPost.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(logoPost.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        // Admin restores -> organization can log in and workspace is unlocked again.
        using var restoreResp = await admin.PostFormAsync(
            $"/Admin/Organizations/Restore/{orgId}",
            new Dictionary<string, string>(),
            "/Admin/Organizations"
        );
        Assert.That(restoreResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        using var restoredClient = factory.CreateNoRedirectClient();
        using var restoredLogin = await restoredClient.LoginAsync(trimmedEmail, orgPass);
        Assert.That(restoredLogin.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await restoredClient.GetStringAsync("/Organizations/Manage"), Does.Contain("View public page"));

        // Unlinked org user (OrganizationId = null) does NOT hit an infinite 403 loop on /Organizations/Manage.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = await db.Users.SingleAsync(u => u.Email == trimmedEmail);
            user.OrganizationId = null;
            await db.SaveChangesAsync();
        }

        using var unlinkedResp = await restoredClient.GetAsync("/Organizations/Manage");
        Assert.That(unlinkedResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var unlinkedHtml = await unlinkedResp.Content.ReadAsStringAsync();
        Assert.That(unlinkedHtml, Does.Contain("No organization is linked to your account"));
    }

    [Test]
    public async Task Duplicate_email_on_organization_registration_keeps_wizard_on_step_two()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();

        using var dupEmail = await PostOrganizationRegistrationAsync(
            client,
            RegistrationFields(
                "Step Two Error Org",
                "STEP2",
                "Organization registration whose duplicate email error should stay on step 2.",
                DemoDataSeeder.StudentEmail,
                "OrgSignup@2026!"
            )
        );

        Assert.That(dupEmail.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await dupEmail.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("data-initial-step=\"2\""));
        Assert.That(html, Does.Contain("validation-summary-errors"));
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
