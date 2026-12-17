using System.Net;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

[TestFixture]
public sealed class AdminTests
{
    [Test]
    public async Task Administrator_can_view_only_events_awaiting_approval()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var pendingId = await EventIdByTitleAsync(factory, DemoDataSeeder.PendingEventTitle);
        await AddDraftEventAsync(factory, "BE-C3 Hidden Draft");

        var response = await client.GetAsync("/Admin/Events/Pending");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("Pending events"));
        Assert.That(html, Does.Contain(DemoDataSeeder.PendingEventTitle));
        Assert.That(html, Does.Contain($"/Admin/Events/Approve/{pendingId}"));
        Assert.That(html, Does.Contain($"/Admin/Events/Return/{pendingId}"));
        Assert.That(html, Does.Not.Contain(DemoDataSeeder.FullEventTitle));
        Assert.That(html, Does.Not.Contain("BE-C3 Hidden Draft"));
    }

    [Test]
    public async Task Administrator_can_approve_a_pending_event()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var eventId = await EventIdByTitleAsync(factory, DemoDataSeeder.PendingEventTitle);

        var response = await client.PostFormAsync(
            $"/Admin/Events/Approve/{eventId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Events/Pending"
        );

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Does.Contain("/Admin/Events/Pending"));
        Assert.That(await EventStatusByIdAsync(factory, eventId), Is.EqualTo(EventStatus.Approved));
        Assert.That(await UpdatedAtByIdAsync(factory, eventId), Is.Not.Null);

        var html = await client.GetStringAsync("/Admin/Events/Pending");
        Assert.That(html, Does.Contain("Event approved."));
        Assert.That(html, Does.Not.Contain(DemoDataSeeder.PendingEventTitle));
    }

    [Test]
    public async Task Administrator_can_return_a_pending_event_without_adding_a_return_reason_column()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var eventId = await EventIdByTitleAsync(factory, DemoDataSeeder.PendingEventTitle);
        const string reason = "Needs a clearer venue description.";

        var response = await client.PostFormAsync(
            $"/Admin/Events/Return/{eventId}",
            new Dictionary<string, string> { ["reason"] = reason },
            tokenFromPage: "/Admin/Events/Pending"
        );

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Does.Contain("/Admin/Events/Pending"));
        Assert.That(await EventStatusByIdAsync(factory, eventId), Is.EqualTo(EventStatus.Rejected));
        Assert.That(await UpdatedAtByIdAsync(factory, eventId), Is.Not.Null);

        var html = await client.GetStringAsync("/Admin/Events/Pending");
        Assert.That(html, Does.Contain("Event returned to the organization."));
        Assert.That(html, Does.Not.Contain(DemoDataSeeder.PendingEventTitle));
        Assert.That(html, Does.Not.Contain(reason));

        var detailsHtml = await client.GetStringAsync($"/Admin/Events/Details/{eventId}");
        Assert.That(detailsHtml, Does.Contain("Returned with reason"));
        Assert.That(detailsHtml, Does.Contain(reason));
    }

    [Test]
    public async Task Return_requires_a_reason()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var eventId = await EventIdByTitleAsync(factory, DemoDataSeeder.PendingEventTitle);

        var response = await client.PostFormAsync(
            $"/Admin/Events/Return/{eventId}",
            new Dictionary<string, string> { ["reason"] = "   " },
            tokenFromPage: "/Admin/Events/Pending"
        );

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await EventStatusByIdAsync(factory, eventId), Is.EqualTo(EventStatus.PendingApproval));
        Assert.That(await UpdatedAtByIdAsync(factory, eventId), Is.Null);

        var html = await client.GetStringAsync("/Admin/Events/Pending");
        Assert.That(html, Does.Contain("A return reason is required."));
    }

    [Test]
    public async Task Administrator_cannot_moderate_an_event_that_is_not_pending()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var eventId = await EventIdByTitleAsync(factory, DemoDataSeeder.FullEventTitle);

        var approve = await client.PostFormAsync(
            $"/Admin/Events/Approve/{eventId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Events/Pending"
        );
        Assert.That(approve.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await EventStatusByIdAsync(factory, eventId), Is.EqualTo(EventStatus.Approved));
        Assert.That(
            await client.GetStringAsync("/Admin/Events/Pending"),
            Does.Contain("Only events awaiting approval can be approved.")
        );

        var returned = await client.PostFormAsync(
            $"/Admin/Events/Return/{eventId}",
            new Dictionary<string, string> { ["reason"] = "Not eligible." },
            tokenFromPage: "/Admin/Events/Pending"
        );
        Assert.That(returned.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await EventStatusByIdAsync(factory, eventId), Is.EqualTo(EventStatus.Approved));
        Assert.That(
            await client.GetStringAsync("/Admin/Events/Pending"),
            Does.Contain("Only events awaiting approval can be returned.")
        );
    }

    [Test]
    public async Task Moderating_a_missing_event_returns_not_found()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        const int missingId = int.MaxValue;

        var approve = await client.PostFormAsync(
            $"/Admin/Events/Approve/{missingId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Events/Pending"
        );
        var returned = await client.PostFormAsync(
            $"/Admin/Events/Return/{missingId}",
            new Dictionary<string, string> { ["reason"] = "Missing event." },
            tokenFromPage: "/Admin/Events/Pending"
        );

        Assert.That(approve.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(returned.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Anonymous_student_and_organizer_cannot_access_or_moderate_pending_events()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var eventId = await EventIdByTitleAsync(factory, DemoDataSeeder.PendingEventTitle);

        var anonymous = factory.CreateNoRedirectClient();
        var anonymousPage = await anonymous.GetAsync("/Admin/Events/Pending");
        Assert.That(anonymousPage.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(anonymousPage.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));

        var anonymousPost = await anonymous.PostAsync(
            $"/Admin/Events/Approve/{eventId}",
            new FormUrlEncodedContent(new Dictionary<string, string>())
        );
        Assert.That(anonymousPost.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(anonymousPost.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));

        var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var studentPage = await student.GetAsync("/Admin/Events/Pending");
        Assert.That(studentPage.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(studentPage.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        var studentPost = await student.PostAsync(
            $"/Admin/Events/Approve/{eventId}",
            new FormUrlEncodedContent(new Dictionary<string, string>())
        );
        Assert.That(studentPost.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(studentPost.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        var organizer = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var organizerPage = await organizer.GetAsync("/Admin/Events/Pending");
        Assert.That(organizerPage.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(organizerPage.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        var organizerPost = await organizer.PostAsync(
            $"/Admin/Events/Return/{eventId}",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["reason"] = "Unauthorized." })
        );
        Assert.That(organizerPost.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(organizerPost.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));
        Assert.That(await EventStatusByIdAsync(factory, eventId), Is.EqualTo(EventStatus.PendingApproval));
    }

    [Test]
    public async Task Moderation_posts_require_antiforgery_tokens()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var eventId = await EventIdByTitleAsync(factory, DemoDataSeeder.PendingEventTitle);

        var approve = await client.PostFormAsync($"/Admin/Events/Approve/{eventId}", new Dictionary<string, string>());
        var returned = await client.PostFormAsync(
            $"/Admin/Events/Return/{eventId}",
            new Dictionary<string, string> { ["reason"] = "Missing token." }
        );

        Assert.That(approve.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(returned.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await EventStatusByIdAsync(factory, eventId), Is.EqualTo(EventStatus.PendingApproval));
    }

    [Test]
    public async Task Administrator_can_view_organizations_and_verify_a_pending_organization()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var pendingId = await OrganizationIdByShortCodeAsync(factory, "CNCP");
        var verifiedId = await OrganizationIdByShortCodeAsync(factory, "AWSCC");

        var page = await client.GetAsync("/Admin/Organizations");
        Assert.That(page.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await page.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("Organizations"));
        Assert.That(html, Does.Contain("CNCP"));
        Assert.That(html, Does.Contain("AWSCC"));
        Assert.That(html, Does.Contain($"/Admin/Organizations/Verify/{pendingId}"));
        Assert.That(html, Does.Not.Contain($"/Admin/Organizations/Verify/{verifiedId}"));

        var response = await client.PostFormAsync(
            $"/Admin/Organizations/Verify/{pendingId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Organizations"
        );

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Does.Contain("/Admin/Organizations"));
        Assert.That(await OrganizationStatusByIdAsync(factory, pendingId), Is.EqualTo(OrganizationStatus.Verified));

        var after = await client.GetStringAsync("/Admin/Organizations");
        Assert.That(after, Does.Contain("Organization verified."));
        Assert.That(after, Does.Not.Contain($"/Admin/Organizations/Verify/{pendingId}"));
    }

    [Test]
    public async Task Administrator_cannot_verify_a_non_pending_or_missing_organization()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var verifiedId = await OrganizationIdByShortCodeAsync(factory, "AWSCC");

        var response = await client.PostFormAsync(
            $"/Admin/Organizations/Verify/{verifiedId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Organizations"
        );
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Does.Contain("/Admin/Organizations"));
        Assert.That(await OrganizationStatusByIdAsync(factory, verifiedId), Is.EqualTo(OrganizationStatus.Verified));
        Assert.That(
            await client.GetStringAsync("/Admin/Organizations"),
            Does.Contain("Only pending organizations can be verified.")
        );

        var missing = await client.PostFormAsync(
            "/Admin/Organizations/Verify/2147483647",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Organizations"
        );
        Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Anonymous_student_and_organizer_cannot_access_or_verify_organizations()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var pendingId = await OrganizationIdByShortCodeAsync(factory, "CNCP");

        var anonymous = factory.CreateNoRedirectClient();
        var anonymousPage = await anonymous.GetAsync("/Admin/Organizations");
        Assert.That(anonymousPage.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(anonymousPage.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));
        var anonymousPost = await anonymous.PostAsync(
            $"/Admin/Organizations/Verify/{pendingId}",
            new FormUrlEncodedContent(new Dictionary<string, string>())
        );
        Assert.That(anonymousPost.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(anonymousPost.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));

        var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var studentPage = await student.GetAsync("/Admin/Organizations");
        Assert.That(studentPage.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(studentPage.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));
        var studentPost = await student.PostAsync(
            $"/Admin/Organizations/Verify/{pendingId}",
            new FormUrlEncodedContent(new Dictionary<string, string>())
        );
        Assert.That(studentPost.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(studentPost.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        var organizer = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var organizerPage = await organizer.GetAsync("/Admin/Organizations");
        Assert.That(organizerPage.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(organizerPage.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));
        var organizerPost = await organizer.PostAsync(
            $"/Admin/Organizations/Verify/{pendingId}",
            new FormUrlEncodedContent(new Dictionary<string, string>())
        );
        Assert.That(organizerPost.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(organizerPost.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        Assert.That(await OrganizationStatusByIdAsync(factory, pendingId), Is.EqualTo(OrganizationStatus.Pending));
    }

    [Test]
    public async Task Verify_organization_post_requires_antiforgery_token()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var pendingId = await OrganizationIdByShortCodeAsync(factory, "CNCP");

        var response = await client.PostFormAsync(
            $"/Admin/Organizations/Verify/{pendingId}",
            new Dictionary<string, string>()
        );

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await OrganizationStatusByIdAsync(factory, pendingId), Is.EqualTo(OrganizationStatus.Pending));
    }

    [Test]
    public async Task Administrator_can_view_users_and_assign_roles()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var studentId = await UserIdByEmailAsync(factory, DemoDataSeeder.StudentEmail);
        var orgId = await OrganizationIdByShortCodeAsync(factory, "AWSCC");

        var page = await client.GetAsync("/Admin/Users");
        Assert.That(page.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await page.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain("Users"));
        Assert.That(html, Does.Contain(DemoDataSeeder.StudentEmail));

        var toOrg = await client.PostFormAsync(
            "/Admin/Users/SetRole",
            new Dictionary<string, string>
            {
                ["userId"] = studentId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["role"] = AppRoles.Organization,
                ["organizationId"] = orgId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            },
            tokenFromPage: "/Admin/Users"
        );
        Assert.That(toOrg.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(toOrg.Headers.Location!.OriginalString, Does.Contain("/Admin/Users"));
        Assert.That(await SingleRoleNameAsync(factory, studentId), Is.EqualTo(AppRoles.Organization));
        Assert.That(await UserOrganizationIdAsync(factory, studentId), Is.EqualTo(orgId));

        var toStudent = await client.PostFormAsync(
            "/Admin/Users/SetRole",
            new Dictionary<string, string>
            {
                ["userId"] = studentId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["role"] = AppRoles.Student,
                ["organizationId"] = string.Empty,
            },
            tokenFromPage: "/Admin/Users"
        );
        Assert.That(toStudent.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await SingleRoleNameAsync(factory, studentId), Is.EqualTo(AppRoles.Student));
        Assert.That(await UserOrganizationIdAsync(factory, studentId), Is.Null);
        Assert.That(await client.GetStringAsync("/Admin/Users"), Does.Contain("User role updated."));
    }

    [Test]
    public async Task Administrator_cannot_demote_self_or_set_invalid_role()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var adminId = await UserIdByEmailAsync(factory, DemoDataSeeder.AdminEmail);
        var studentId = await UserIdByEmailAsync(factory, DemoDataSeeder.StudentEmail);

        var selfDemote = await client.PostFormAsync(
            "/Admin/Users/SetRole",
            new Dictionary<string, string>
            {
                ["userId"] = adminId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["role"] = AppRoles.Student,
            },
            tokenFromPage: "/Admin/Users"
        );
        Assert.That(selfDemote.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await SingleRoleNameAsync(factory, adminId), Is.EqualTo(AppRoles.Administrator));
        Assert.That(
            await client.GetStringAsync("/Admin/Users"),
            Does.Contain("cannot remove your own Administrator role")
        );

        var invalidRole = await client.PostFormAsync(
            "/Admin/Users/SetRole",
            new Dictionary<string, string>
            {
                ["userId"] = studentId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["role"] = "NotARole",
            },
            tokenFromPage: "/Admin/Users"
        );
        Assert.That(invalidRole.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await SingleRoleNameAsync(factory, studentId), Is.EqualTo(AppRoles.Student));
        Assert.That(await client.GetStringAsync("/Admin/Users"), Does.Contain("Select a valid role."));

        var missingOrg = await client.PostFormAsync(
            "/Admin/Users/SetRole",
            new Dictionary<string, string>
            {
                ["userId"] = studentId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["role"] = AppRoles.Organization,
                ["organizationId"] = string.Empty,
            },
            tokenFromPage: "/Admin/Users"
        );
        Assert.That(missingOrg.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await SingleRoleNameAsync(factory, studentId), Is.EqualTo(AppRoles.Student));
        Assert.That(
            await client.GetStringAsync("/Admin/Users"),
            Does.Contain("Select an organization for the Organization role.")
        );
    }

    [Test]
    public async Task Anonymous_student_and_organizer_cannot_access_or_set_roles()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var studentId = await UserIdByEmailAsync(factory, DemoDataSeeder.StudentEmail);

        var anonymous = factory.CreateNoRedirectClient();
        var anonymousPage = await anonymous.GetAsync("/Admin/Users");
        Assert.That(anonymousPage.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(anonymousPage.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));
        var anonymousPost = await anonymous.PostAsync(
            "/Admin/Users/SetRole",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["userId"] = studentId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["role"] = AppRoles.Administrator,
                }
            )
        );
        Assert.That(anonymousPost.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(anonymousPost.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));

        var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var studentPage = await student.GetAsync("/Admin/Users");
        Assert.That(studentPage.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(studentPage.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        var organizer = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var organizerPost = await organizer.PostAsync(
            "/Admin/Users/SetRole",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["userId"] = studentId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["role"] = AppRoles.Administrator,
                }
            )
        );
        Assert.That(organizerPost.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(organizerPost.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));
        Assert.That(await SingleRoleNameAsync(factory, studentId), Is.EqualTo(AppRoles.Student));
    }

    [Test]
    public async Task Set_role_post_requires_antiforgery_token()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var studentId = await UserIdByEmailAsync(factory, DemoDataSeeder.StudentEmail);

        var response = await client.PostFormAsync(
            "/Admin/Users/SetRole",
            new Dictionary<string, string>
            {
                ["userId"] = studentId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["role"] = AppRoles.Administrator,
            }
        );

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await SingleRoleNameAsync(factory, studentId), Is.EqualTo(AppRoles.Student));
    }

    private static async Task<int> EventIdByTitleAsync(CCIScoveryWebApplicationFactory factory, string title)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Events.AsNoTracking().Where(e => e.Title == title).Select(e => e.EventId).SingleAsync();
    }

    private static async Task<EventStatus> EventStatusByIdAsync(CCIScoveryWebApplicationFactory factory, int eventId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Events.AsNoTracking().Where(e => e.EventId == eventId).Select(e => e.Status).SingleAsync();
    }

    private static async Task<DateTime?> UpdatedAtByIdAsync(CCIScoveryWebApplicationFactory factory, int eventId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db
            .Events.AsNoTracking()
            .Where(e => e.EventId == eventId)
            .Select(e => e.UpdatedAtUtc)
            .SingleAsync();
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

    private static async Task<OrganizationStatus> OrganizationStatusByIdAsync(
        CCIScoveryWebApplicationFactory factory,
        int organizationId
    )
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db
            .Organizations.AsNoTracking()
            .Where(o => o.OrganizationId == organizationId)
            .Select(o => o.Status)
            .SingleAsync();
    }

    private static async Task<int> UserIdByEmailAsync(CCIScoveryWebApplicationFactory factory, string email)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users.AsNoTracking().Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
    }

    private static async Task<string> SingleRoleNameAsync(CCIScoveryWebApplicationFactory factory, int userId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db
            .UserRoles.Where(ur => ur.UserId == userId)
            .Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name!)
            .SingleAsync();
    }

    private static async Task<int?> UserOrganizationIdAsync(CCIScoveryWebApplicationFactory factory, int userId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.OrganizationId).SingleAsync();
    }

    [Test]
    public async Task Approved_events_view_lists_upcoming_and_past_approved_events_with_filters()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var now = DateTime.UtcNow;
        var pastId = await AddEventAsync(factory, "AE Past Approved", EventStatus.Approved, now.AddDays(-10), 3);
        await AddEventAsync(factory, "AE Older Past Approved", EventStatus.Approved, now.AddDays(-30), 3);

        var all = await GetHtmlAsync(client, "/Admin/Events/Approved");
        var allExplicit = await GetHtmlAsync(client, "/Admin/Events/Approved?scope=all");
        var upcoming = await GetHtmlAsync(client, "/Admin/Events/Approved?scope=upcoming");
        var past = await GetHtmlAsync(client, "/Admin/Events/Approved?scope=past");
        var unknownScope = await GetHtmlAsync(client, "/Admin/Events/Approved?scope=bogus");

        Assert.That(all, Does.Contain("Approved events"));
        Assert.That(all, Does.Contain(DemoDataSeeder.FullEventTitle));
        Assert.That(all, Does.Contain("AE Past Approved"));
        Assert.That(all, Does.Contain($"/Admin/Events/Details/{pastId}"));

        using var detailsResponse = await client.GetAsync($"/Admin/Events/Details/{pastId}");
        Assert.That(detailsResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detailsHtml = await detailsResponse.Content.ReadAsStringAsync();
        Assert.That(detailsHtml, Does.Contain("AE Past Approved"));
        Assert.That(detailsHtml, Does.Contain("Event used to verify the administrator approved events view."));
        Assert.That(
            all.IndexOf(DemoDataSeeder.FullEventTitle, StringComparison.Ordinal),
            Is.LessThan(all.IndexOf("AE Past Approved", StringComparison.Ordinal)),
            "Upcoming approved events should be listed before past ones."
        );
        Assert.That(
            all.IndexOf("AE Past Approved", StringComparison.Ordinal),
            Is.LessThan(all.IndexOf("AE Older Past Approved", StringComparison.Ordinal)),
            "Past events should be listed most recent first."
        );
        foreach (var html in new[] { allExplicit, unknownScope })
        {
            Assert.That(html, Does.Contain(DemoDataSeeder.FullEventTitle));
            Assert.That(html, Does.Contain("AE Past Approved"));
            Assert.That(html, Does.Contain("AE Older Past Approved"));
        }

        Assert.That(upcoming, Does.Contain(DemoDataSeeder.FullEventTitle));
        Assert.That(upcoming, Does.Not.Contain("AE Past Approved"));
        Assert.That(upcoming, Does.Not.Contain("AE Older Past Approved"));

        Assert.That(past, Does.Contain("AE Past Approved"));
        Assert.That(past, Does.Contain("AE Older Past Approved"));
        Assert.That(past, Does.Not.Contain(DemoDataSeeder.FullEventTitle));
    }

    [Test]
    public async Task Approved_events_view_never_shows_unapproved_events_in_any_scope()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var now = DateTime.UtcNow;
        var hidden = new List<string>();
        foreach (
            var status in new[]
            {
                EventStatus.Draft,
                EventStatus.PendingApproval,
                EventStatus.Rejected,
                EventStatus.Cancelled,
                EventStatus.Completed,
            }
        )
        {
            var future = $"AE Hidden Future {status}";
            var past = $"AE Hidden Past {status}";
            await AddEventAsync(factory, future, status, now.AddDays(7), 3);
            await AddEventAsync(factory, past, status, now.AddDays(-7), 3);
            hidden.Add(future);
            hidden.Add(past);
        }
        await AddEventAsync(factory, "AE Visible Past Approved", EventStatus.Approved, now.AddDays(-7), 3);

        foreach (var scope in new[] { "all", "upcoming", "past" })
        {
            var html = await GetHtmlAsync(client, $"/Admin/Events/Approved?scope={scope}");

            Assert.That(html, Does.Not.Contain(DemoDataSeeder.PendingEventTitle));
            foreach (var title in hidden)
            {
                Assert.That(html, Does.Not.Contain(title));
            }
        }

        Assert.That(
            await GetHtmlAsync(client, "/Admin/Events/Approved?scope=past"),
            Does.Contain("AE Visible Past Approved")
        );
    }

    [Test]
    public async Task Returned_event_does_not_appear_in_approved_events_but_approved_event_does()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var eventId = await EventIdByTitleAsync(factory, DemoDataSeeder.PendingEventTitle);

        Assert.That(
            await GetHtmlAsync(client, "/Admin/Events/Approved"),
            Does.Not.Contain(DemoDataSeeder.PendingEventTitle)
        );

        var returned = await client.PostFormAsync(
            $"/Admin/Events/Return/{eventId}",
            new Dictionary<string, string> { ["reason"] = "Please add a venue map." },
            tokenFromPage: "/Admin/Events/Pending"
        );
        Assert.That(returned.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(
            await GetHtmlAsync(client, "/Admin/Events/Approved"),
            Does.Not.Contain(DemoDataSeeder.PendingEventTitle)
        );

        var unapprovedId = await AddEventAsync(
            factory,
            "AE Late Approval",
            EventStatus.PendingApproval,
            DateTime.UtcNow.AddDays(3),
            3
        );
        var approve = await client.PostFormAsync(
            $"/Admin/Events/Approve/{unapprovedId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Events/Pending"
        );
        Assert.That(approve.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(
            await GetHtmlAsync(client, "/Admin/Events/Approved?scope=upcoming"),
            Does.Contain("AE Late Approval")
        );
    }

    [Test]
    public async Task Admin_dashboard_and_navigation_link_to_approved_events()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);

        var html = await GetHtmlAsync(client, "/Admin");

        Assert.That(html, Does.Contain("href=\"/Admin/Events/Approved\""));
        Assert.That(html, Does.Contain("href=\"/Admin/Events/Pending\""));
    }

    [Test]
    public async Task Anonymous_student_and_organizer_cannot_access_approved_events()
    {
        using var factory = new CCIScoveryWebApplicationFactory();

        var anonymous = factory.CreateNoRedirectClient();
        var anonymousPage = await anonymous.GetAsync("/Admin/Events/Approved");
        Assert.That(anonymousPage.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(anonymousPage.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));

        var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var studentPage = await student.GetAsync("/Admin/Events/Approved?scope=past");
        Assert.That(studentPage.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(studentPage.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        var organizer = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var organizerPage = await organizer.GetAsync("/Admin/Events/Approved");
        Assert.That(organizerPage.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(organizerPage.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));
    }

    [Test]
    public async Task Administrator_saving_own_unchanged_role_keeps_admin_signed_in()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var adminId = await UserIdByEmailAsync(factory, DemoDataSeeder.AdminEmail);

        using var response = await client.PostFormAsync(
            "/Admin/Users/SetRole",
            new Dictionary<string, string>
            {
                ["userId"] = adminId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["role"] = AppRoles.Administrator,
            },
            tokenFromPage: "/Admin/Users"
        );

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Does.Contain("/Admin/Users"));
        Assert.That(await SingleRoleNameAsync(factory, adminId), Is.EqualTo(AppRoles.Administrator));

        var usersHtml = await GetHtmlAsync(client, "/Admin/Users");
        Assert.That(usersHtml, Does.Contain("No role changes were needed."));

        using var dashboard = await client.GetAsync("/Admin");
        Assert.That(dashboard.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await dashboard.Content.ReadAsStringAsync(), Does.Contain("Admin dashboard"));
    }

    [Test]
    public async Task Administrator_cannot_approve_past_event_or_event_from_unverified_organization()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var now = DateTime.UtcNow;

        var pastPendingId = await AddEventAsync(
            factory,
            "AE Past Pending Event",
            EventStatus.PendingApproval,
            now.AddDays(-2),
            2
        );
        var pendingOrgEventId = await AddEventForOrganizationAsync(
            factory,
            "CNCP",
            "AE Pending Org Event",
            EventStatus.PendingApproval,
            now.AddDays(5),
            2
        );

        int suspendedOrgEventId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var creator = await db.Users.SingleAsync(u => u.Email == DemoDataSeeder.OrganizerEmail);
            var suspendedOrg = new CCIScovery.Web.Models.Organization
            {
                Name = "Suspended Society",
                ShortCode = "SUSP",
                Description = "Suspended organization used for approval guard verification.",
                Status = OrganizationStatus.Suspended,
            };
            db.Organizations.Add(suspendedOrg);
            await db.SaveChangesAsync();

            var startUtc = now.AddDays(6);
            var suspendedEvent = new CCIScovery.Web.Models.Event
            {
                OrganizationId = suspendedOrg.OrganizationId,
                CreatedByUserId = creator.Id,
                Title = "AE Suspended Org Event",
                Description = "Pending event owned by a suspended organization.",
                Category = EventCategory.Seminar,
                EventType = EventType.OnSite,
                StartDateUtc = startUtc,
                EndDateUtc = startUtc.AddHours(2),
                RegistrationDeadlineUtc = startUtc.AddDays(-1),
                Venue = "Lab 2",
                Capacity = 25,
                Status = EventStatus.PendingApproval,
            };
            db.Events.Add(suspendedEvent);
            await db.SaveChangesAsync();
            suspendedOrgEventId = suspendedEvent.EventId;
        }

        using var pastResponse = await client.PostFormAsync(
            $"/Admin/Events/Approve/{pastPendingId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Events/Pending"
        );
        Assert.That(pastResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await EventStatusByIdAsync(factory, pastPendingId), Is.EqualTo(EventStatus.PendingApproval));
        Assert.That(
            await GetHtmlAsync(client, "/Admin/Events/Pending"),
            Does.Contain("This event has already ended and cannot be approved.")
        );

        using var pendingOrgResponse = await client.PostFormAsync(
            $"/Admin/Events/Approve/{pendingOrgEventId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Events/Pending"
        );
        Assert.That(pendingOrgResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await EventStatusByIdAsync(factory, pendingOrgEventId), Is.EqualTo(EventStatus.PendingApproval));
        Assert.That(
            await GetHtmlAsync(client, "/Admin/Events/Pending"),
            Does.Contain("Only events from verified organizations can be approved.")
        );

        using var suspendedOrgResponse = await client.PostFormAsync(
            $"/Admin/Events/Approve/{suspendedOrgEventId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Events/Pending"
        );
        Assert.That(suspendedOrgResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await EventStatusByIdAsync(factory, suspendedOrgEventId), Is.EqualTo(EventStatus.PendingApproval));
        Assert.That(
            await GetHtmlAsync(client, "/Admin/Events/Pending"),
            Does.Contain("Only events from verified organizations can be approved.")
        );
    }

    [Test]
    public async Task EventDetails_enforces_404_moderation_actions_and_returnScope_normalization()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);

        Assert.That(
            (await admin.GetAsync("/Admin/Events/Details/2147483647")).StatusCode,
            Is.EqualTo(HttpStatusCode.NotFound)
        );

        var now = DateTime.UtcNow;
        var pendingId = await AddEventAsync(
            factory,
            "AD Pending Detail",
            EventStatus.PendingApproval,
            now.AddDays(5),
            2
        );
        var draftId = await AddEventAsync(factory, "AD Draft Detail", EventStatus.Draft, now.AddDays(6), 2);

        var pendingHtml = await GetHtmlAsync(admin, $"/Admin/Events/Details/{pendingId}?returnScope=pending");
        Assert.That(pendingHtml, Does.Contain($"/Admin/Events/Approve/{pendingId}"));
        Assert.That(pendingHtml, Does.Contain($"/Admin/Events/Return/{pendingId}"));
        Assert.That(pendingHtml, Does.Contain("href=\"/Admin/Events/Pending\""));

        var draftHtml = await GetHtmlAsync(admin, $"/Admin/Events/Details/{draftId}?returnScope=upcoming");
        Assert.That(draftHtml, Does.Not.Contain($"/Admin/Events/Approve/{draftId}"));
        Assert.That(draftHtml, Does.Not.Contain($"/Admin/Events/Return/{draftId}"));
        Assert.That(draftHtml, Does.Contain("Read-only administrator view"));
        Assert.That(draftHtml, Does.Contain("href=\"/Admin/Events/Approved?scope=upcoming\""));

        // Unknown / malicious returnScope falls back safely.
        var evilHtml = await GetHtmlAsync(admin, $"/Admin/Events/Details/{draftId}?returnScope=https://evil.example");
        Assert.That(evilHtml, Does.Not.Contain("evil.example"));
        Assert.That(evilHtml, Does.Contain("href=\"/Admin/Events/Approved\""));
    }

    [Test]
    public async Task Administrator_can_reject_a_pending_organization_and_cannot_reject_non_pending_or_missing()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var pendingId = await OrganizationIdByShortCodeAsync(factory, "CNCP");
        var verifiedId = await OrganizationIdByShortCodeAsync(factory, "AWSCC");

        var initialHtml = await GetHtmlAsync(client, "/Admin/Organizations");
        Assert.That(initialHtml, Does.Contain($"/Admin/Organizations/Reject/{pendingId}"));
        Assert.That(initialHtml, Does.Not.Contain($"/Admin/Organizations/Reject/{verifiedId}"));

        using var rejectPending = await client.PostFormAsync(
            $"/Admin/Organizations/Reject/{pendingId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Organizations"
        );
        Assert.That(rejectPending.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(rejectPending.Headers.Location!.OriginalString, Does.Contain("/Admin/Organizations"));
        Assert.That(await OrganizationStatusByIdAsync(factory, pendingId), Is.EqualTo(OrganizationStatus.Suspended));

        var afterRejectHtml = await GetHtmlAsync(client, "/Admin/Organizations");
        Assert.That(afterRejectHtml, Does.Contain("Organization rejected."));
        Assert.That(afterRejectHtml, Does.Not.Contain($"/Admin/Organizations/Reject/{pendingId}"));
        Assert.That(afterRejectHtml, Does.Not.Contain($"/Admin/Organizations/Verify/{pendingId}"));

        using var rejectVerified = await client.PostFormAsync(
            $"/Admin/Organizations/Reject/{verifiedId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Organizations"
        );
        Assert.That(rejectVerified.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(rejectVerified.Headers.Location!.OriginalString, Does.Contain("/Admin/Organizations"));
        Assert.That(await OrganizationStatusByIdAsync(factory, verifiedId), Is.EqualTo(OrganizationStatus.Verified));
        Assert.That(
            await GetHtmlAsync(client, "/Admin/Organizations"),
            Does.Contain("Only pending organizations can be rejected.")
        );

        using var rejectMissing = await client.PostFormAsync(
            "/Admin/Organizations/Reject/2147483647",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Organizations"
        );
        Assert.That(rejectMissing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Anonymous_student_organizer_and_missing_antiforgery_cannot_reject_organizations()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var pendingId = await OrganizationIdByShortCodeAsync(factory, "CNCP");

        using var anonymous = factory.CreateNoRedirectClient();
        using var anonymousPost = await anonymous.PostAsync(
            $"/Admin/Organizations/Reject/{pendingId}",
            new FormUrlEncodedContent(new Dictionary<string, string>())
        );
        Assert.That(anonymousPost.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(anonymousPost.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));

        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        using var studentPost = await student.PostAsync(
            $"/Admin/Organizations/Reject/{pendingId}",
            new FormUrlEncodedContent(new Dictionary<string, string>())
        );
        Assert.That(studentPost.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(studentPost.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        using var organizer = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        using var organizerPost = await organizer.PostAsync(
            $"/Admin/Organizations/Reject/{pendingId}",
            new FormUrlEncodedContent(new Dictionary<string, string>())
        );
        Assert.That(organizerPost.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(organizerPost.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        using var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        using var missingTokenPost = await admin.PostFormAsync(
            $"/Admin/Organizations/Reject/{pendingId}",
            new Dictionary<string, string>()
        );
        Assert.That(missingTokenPost.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        Assert.That(await OrganizationStatusByIdAsync(factory, pendingId), Is.EqualTo(OrganizationStatus.Pending));
    }

    [Test]
    public async Task Administrator_can_restore_suspended_organization_and_guards_non_suspended_and_rbac()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var pendingId = await OrganizationIdByShortCodeAsync(factory, "CNCP");
        var verifiedId = await OrganizationIdByShortCodeAsync(factory, "AWSCC");

        using var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);

        // Reject CNCP so it becomes Suspended.
        using var rejectResp = await admin.PostFormAsync(
            $"/Admin/Organizations/Reject/{pendingId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Organizations"
        );
        Assert.That(rejectResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await OrganizationStatusByIdAsync(factory, pendingId), Is.EqualTo(OrganizationStatus.Suspended));

        var orgPageHtml = await GetHtmlAsync(admin, "/Admin/Organizations");
        Assert.That(orgPageHtml, Does.Contain($"/Admin/Organizations/Restore/{pendingId}"));
        Assert.That(orgPageHtml, Does.Not.Contain($"/Admin/Organizations/Restore/{verifiedId}"));

        // Non-admin / missing antiforgery cannot restore.
        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        using var studentRestore = await student.PostAsync(
            $"/Admin/Organizations/Restore/{pendingId}",
            new FormUrlEncodedContent(new Dictionary<string, string>())
        );
        Assert.That(studentRestore.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        using var missingToken = await admin.PostFormAsync(
            $"/Admin/Organizations/Restore/{pendingId}",
            new Dictionary<string, string>()
        );
        Assert.That(missingToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // Restore suspended organization -> Verified.
        using var restoreResp = await admin.PostFormAsync(
            $"/Admin/Organizations/Restore/{pendingId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Organizations"
        );
        Assert.That(restoreResp.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await OrganizationStatusByIdAsync(factory, pendingId), Is.EqualTo(OrganizationStatus.Verified));
        Assert.That(
            await GetHtmlAsync(admin, "/Admin/Organizations"),
            Does.Contain("Organization restored and verified.")
        );

        // Restoring an already Verified or missing organization is rejected cleanly.
        using var restoreVerified = await admin.PostFormAsync(
            $"/Admin/Organizations/Restore/{verifiedId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Organizations"
        );
        Assert.That(restoreVerified.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(
            await GetHtmlAsync(admin, "/Admin/Organizations"),
            Does.Contain("Only suspended organizations can be restored.")
        );

        using var restoreMissing = await admin.PostFormAsync(
            "/Admin/Organizations/Restore/2147483647",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Organizations"
        );
        Assert.That(restoreMissing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    private static async Task<string> GetHtmlAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return await response.Content.ReadAsStringAsync();
    }

    private static Task<int> AddEventAsync(
        CCIScoveryWebApplicationFactory factory,
        string title,
        EventStatus status,
        DateTime startUtc,
        int durationHours
    ) => AddEventForOrganizationAsync(factory, "AWSCC", title, status, startUtc, durationHours);

    private static async Task<int> AddEventForOrganizationAsync(
        CCIScoveryWebApplicationFactory factory,
        string organizationShortCode,
        string title,
        EventStatus status,
        DateTime startUtc,
        int durationHours
    )
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var organization = await db.Organizations.SingleAsync(o => o.ShortCode == organizationShortCode);
        var creator = await db.Users.SingleAsync(u => u.Email == DemoDataSeeder.OrganizerEmail);
        var evt = new CCIScovery.Web.Models.Event
        {
            OrganizationId = organization.OrganizationId,
            CreatedByUserId = creator.Id,
            Title = title,
            Description = "Event used to verify the administrator approved events view.",
            Category = EventCategory.Workshop,
            EventType = EventType.OnSite,
            StartDateUtc = startUtc,
            EndDateUtc = startUtc.AddHours(durationHours),
            RegistrationDeadlineUtc = startUtc.AddDays(-1),
            Venue = "Lab 1",
            Capacity = 20,
            Status = status,
        };
        db.Events.Add(evt);
        await db.SaveChangesAsync();
        return evt.EventId;
    }

    private static async Task AddDraftEventAsync(CCIScoveryWebApplicationFactory factory, string title)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var organization = await db.Organizations.SingleAsync(o => o.ShortCode == "AWSCC");
        var creator = await db.Users.SingleAsync(u => u.Email == DemoDataSeeder.OrganizerEmail);
        db.Events.Add(
            new CCIScovery.Web.Models.Event
            {
                OrganizationId = organization.OrganizationId,
                CreatedByUserId = creator.Id,
                Title = title,
                Description = "Draft event kept out of the moderation queue.",
                Category = EventCategory.Workshop,
                EventType = EventType.OnSite,
                StartDateUtc = new DateTime(2026, 12, 10, 1, 0, 0, DateTimeKind.Utc),
                EndDateUtc = new DateTime(2026, 12, 10, 3, 0, 0, DateTimeKind.Utc),
                RegistrationDeadlineUtc = new DateTime(2026, 12, 9, 1, 0, 0, DateTimeKind.Utc),
                Venue = "Lab 1",
                Capacity = 20,
                Status = EventStatus.Draft,
            }
        );
        await db.SaveChangesAsync();
    }
}
