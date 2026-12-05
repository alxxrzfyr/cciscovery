using System.Net;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

public sealed class AdminTests
{
    [Fact]
    public async Task Administrator_can_view_only_events_awaiting_approval()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var pendingId = await EventIdByTitleAsync(factory, DemoDataSeeder.PendingEventTitle);
        await AddDraftEventAsync(factory, "BE-C3 Hidden Draft");

        var response = await client.GetAsync("/Admin/Events/Pending");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("Pending events", html);
        Assert.Contains(DemoDataSeeder.PendingEventTitle, html);
        Assert.Contains($"/Admin/Events/Approve/{pendingId}", html);
        Assert.Contains($"/Admin/Events/Return/{pendingId}", html);
        Assert.DoesNotContain(DemoDataSeeder.FullEventTitle, html);
        Assert.DoesNotContain("BE-C3 Hidden Draft", html);
    }

    [Fact]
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

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Admin/Events/Pending", response.Headers.Location!.OriginalString);
        Assert.Equal(EventStatus.Approved, await EventStatusByIdAsync(factory, eventId));
        Assert.NotNull(await UpdatedAtByIdAsync(factory, eventId));

        var html = await client.GetStringAsync("/Admin/Events/Pending");
        Assert.Contains("Event approved.", html);
        Assert.DoesNotContain(DemoDataSeeder.PendingEventTitle, html);
    }

    [Fact]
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

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Admin/Events/Pending", response.Headers.Location!.OriginalString);
        Assert.Equal(EventStatus.Rejected, await EventStatusByIdAsync(factory, eventId));
        Assert.NotNull(await UpdatedAtByIdAsync(factory, eventId));

        var html = await client.GetStringAsync("/Admin/Events/Pending");
        Assert.Contains("Event returned to the organization.", html);
        Assert.DoesNotContain(DemoDataSeeder.PendingEventTitle, html);
        Assert.DoesNotContain(reason, html);
    }

    [Fact]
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

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(EventStatus.PendingApproval, await EventStatusByIdAsync(factory, eventId));
        Assert.Null(await UpdatedAtByIdAsync(factory, eventId));

        var html = await client.GetStringAsync("/Admin/Events/Pending");
        Assert.Contains("A return reason is required.", html);
    }

    [Fact]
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
        Assert.Equal(HttpStatusCode.Redirect, approve.StatusCode);
        Assert.Equal(EventStatus.Approved, await EventStatusByIdAsync(factory, eventId));
        Assert.Contains(
            "Only events awaiting approval can be approved.",
            await client.GetStringAsync("/Admin/Events/Pending")
        );

        var returned = await client.PostFormAsync(
            $"/Admin/Events/Return/{eventId}",
            new Dictionary<string, string> { ["reason"] = "Not eligible." },
            tokenFromPage: "/Admin/Events/Pending"
        );
        Assert.Equal(HttpStatusCode.Redirect, returned.StatusCode);
        Assert.Equal(EventStatus.Approved, await EventStatusByIdAsync(factory, eventId));
        Assert.Contains(
            "Only events awaiting approval can be returned.",
            await client.GetStringAsync("/Admin/Events/Pending")
        );
    }

    [Fact]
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

        Assert.Equal(HttpStatusCode.NotFound, approve.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, returned.StatusCode);
    }

    [Fact]
    public async Task Anonymous_student_and_organizer_cannot_access_or_moderate_pending_events()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var eventId = await EventIdByTitleAsync(factory, DemoDataSeeder.PendingEventTitle);

        var anonymous = factory.CreateNoRedirectClient();
        var anonymousPage = await anonymous.GetAsync("/Admin/Events/Pending");
        Assert.Equal(HttpStatusCode.Redirect, anonymousPage.StatusCode);
        Assert.Contains("/Auth/Login", anonymousPage.Headers.Location!.OriginalString);

        var anonymousPost = await anonymous.PostAsync(
            $"/Admin/Events/Approve/{eventId}",
            new FormUrlEncodedContent(new Dictionary<string, string>())
        );
        Assert.Equal(HttpStatusCode.Redirect, anonymousPost.StatusCode);
        Assert.Contains("/Auth/Login", anonymousPost.Headers.Location!.OriginalString);

        var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var studentPage = await student.GetAsync("/Admin/Events/Pending");
        Assert.Equal(HttpStatusCode.Redirect, studentPage.StatusCode);
        Assert.Contains("/Auth/AccessDenied", studentPage.Headers.Location!.OriginalString);

        var studentPost = await student.PostAsync(
            $"/Admin/Events/Approve/{eventId}",
            new FormUrlEncodedContent(new Dictionary<string, string>())
        );
        Assert.Equal(HttpStatusCode.Redirect, studentPost.StatusCode);
        Assert.Contains("/Auth/AccessDenied", studentPost.Headers.Location!.OriginalString);

        var organizer = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var organizerPage = await organizer.GetAsync("/Admin/Events/Pending");
        Assert.Equal(HttpStatusCode.Redirect, organizerPage.StatusCode);
        Assert.Contains("/Auth/AccessDenied", organizerPage.Headers.Location!.OriginalString);

        var organizerPost = await organizer.PostAsync(
            $"/Admin/Events/Return/{eventId}",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["reason"] = "Unauthorized." })
        );
        Assert.Equal(HttpStatusCode.Redirect, organizerPost.StatusCode);
        Assert.Contains("/Auth/AccessDenied", organizerPost.Headers.Location!.OriginalString);
        Assert.Equal(EventStatus.PendingApproval, await EventStatusByIdAsync(factory, eventId));
    }

    [Fact]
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

        Assert.Equal(HttpStatusCode.BadRequest, approve.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, returned.StatusCode);
        Assert.Equal(EventStatus.PendingApproval, await EventStatusByIdAsync(factory, eventId));
    }

    [Fact]
    public async Task Administrator_can_view_organizations_and_verify_a_pending_organization()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var pendingId = await OrganizationIdByShortCodeAsync(factory, "CNCP");
        var verifiedId = await OrganizationIdByShortCodeAsync(factory, "AWSCC");

        var page = await client.GetAsync("/Admin/Organizations");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("Organizations", html);
        Assert.Contains("CNCP", html);
        Assert.Contains("AWSCC", html);
        Assert.Contains($"/Admin/Organizations/Verify/{pendingId}", html);
        Assert.DoesNotContain($"/Admin/Organizations/Verify/{verifiedId}", html);

        var response = await client.PostFormAsync(
            $"/Admin/Organizations/Verify/{pendingId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Organizations"
        );

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Admin/Organizations", response.Headers.Location!.OriginalString);
        Assert.Equal(OrganizationStatus.Verified, await OrganizationStatusByIdAsync(factory, pendingId));

        var after = await client.GetStringAsync("/Admin/Organizations");
        Assert.Contains("Organization verified.", after);
        Assert.DoesNotContain($"/Admin/Organizations/Verify/{pendingId}", after);
    }

    [Fact]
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
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Admin/Organizations", response.Headers.Location!.OriginalString);
        Assert.Equal(OrganizationStatus.Verified, await OrganizationStatusByIdAsync(factory, verifiedId));
        Assert.Contains(
            "Only pending organizations can be verified.",
            await client.GetStringAsync("/Admin/Organizations")
        );

        var missing = await client.PostFormAsync(
            "/Admin/Organizations/Verify/2147483647",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Organizations"
        );
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Anonymous_student_and_organizer_cannot_access_or_verify_organizations()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var pendingId = await OrganizationIdByShortCodeAsync(factory, "CNCP");

        var anonymous = factory.CreateNoRedirectClient();
        var anonymousPage = await anonymous.GetAsync("/Admin/Organizations");
        Assert.Equal(HttpStatusCode.Redirect, anonymousPage.StatusCode);
        Assert.Contains("/Auth/Login", anonymousPage.Headers.Location!.OriginalString);
        var anonymousPost = await anonymous.PostAsync(
            $"/Admin/Organizations/Verify/{pendingId}",
            new FormUrlEncodedContent(new Dictionary<string, string>())
        );
        Assert.Equal(HttpStatusCode.Redirect, anonymousPost.StatusCode);
        Assert.Contains("/Auth/Login", anonymousPost.Headers.Location!.OriginalString);

        var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var studentPage = await student.GetAsync("/Admin/Organizations");
        Assert.Equal(HttpStatusCode.Redirect, studentPage.StatusCode);
        Assert.Contains("/Auth/AccessDenied", studentPage.Headers.Location!.OriginalString);
        var studentPost = await student.PostAsync(
            $"/Admin/Organizations/Verify/{pendingId}",
            new FormUrlEncodedContent(new Dictionary<string, string>())
        );
        Assert.Equal(HttpStatusCode.Redirect, studentPost.StatusCode);
        Assert.Contains("/Auth/AccessDenied", studentPost.Headers.Location!.OriginalString);

        var organizer = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var organizerPage = await organizer.GetAsync("/Admin/Organizations");
        Assert.Equal(HttpStatusCode.Redirect, organizerPage.StatusCode);
        Assert.Contains("/Auth/AccessDenied", organizerPage.Headers.Location!.OriginalString);
        var organizerPost = await organizer.PostAsync(
            $"/Admin/Organizations/Verify/{pendingId}",
            new FormUrlEncodedContent(new Dictionary<string, string>())
        );
        Assert.Equal(HttpStatusCode.Redirect, organizerPost.StatusCode);
        Assert.Contains("/Auth/AccessDenied", organizerPost.Headers.Location!.OriginalString);

        Assert.Equal(OrganizationStatus.Pending, await OrganizationStatusByIdAsync(factory, pendingId));
    }

    [Fact]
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

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(OrganizationStatus.Pending, await OrganizationStatusByIdAsync(factory, pendingId));
    }

    [Fact]
    public async Task Administrator_can_view_users_and_assign_roles()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var studentId = await UserIdByEmailAsync(factory, DemoDataSeeder.StudentEmail);
        var orgId = await OrganizationIdByShortCodeAsync(factory, "AWSCC");

        var page = await client.GetAsync("/Admin/Users");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("Users", html);
        Assert.Contains(DemoDataSeeder.StudentEmail, html);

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
        Assert.Equal(HttpStatusCode.Redirect, toOrg.StatusCode);
        Assert.Contains("/Admin/Users", toOrg.Headers.Location!.OriginalString);
        Assert.Equal(AppRoles.Organization, await SingleRoleNameAsync(factory, studentId));
        Assert.Equal(orgId, await UserOrganizationIdAsync(factory, studentId));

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
        Assert.Equal(HttpStatusCode.Redirect, toStudent.StatusCode);
        Assert.Equal(AppRoles.Student, await SingleRoleNameAsync(factory, studentId));
        Assert.Null(await UserOrganizationIdAsync(factory, studentId));
        Assert.Contains("User role updated.", await client.GetStringAsync("/Admin/Users"));
    }

    [Fact]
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
        Assert.Equal(HttpStatusCode.Redirect, selfDemote.StatusCode);
        Assert.Equal(AppRoles.Administrator, await SingleRoleNameAsync(factory, adminId));
        Assert.Contains("cannot remove your own Administrator role", await client.GetStringAsync("/Admin/Users"));

        var invalidRole = await client.PostFormAsync(
            "/Admin/Users/SetRole",
            new Dictionary<string, string>
            {
                ["userId"] = studentId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["role"] = "NotARole",
            },
            tokenFromPage: "/Admin/Users"
        );
        Assert.Equal(HttpStatusCode.Redirect, invalidRole.StatusCode);
        Assert.Equal(AppRoles.Student, await SingleRoleNameAsync(factory, studentId));
        Assert.Contains("Select a valid role.", await client.GetStringAsync("/Admin/Users"));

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
        Assert.Equal(HttpStatusCode.Redirect, missingOrg.StatusCode);
        Assert.Equal(AppRoles.Student, await SingleRoleNameAsync(factory, studentId));
        Assert.Contains(
            "Select an organization for the Organization role.",
            await client.GetStringAsync("/Admin/Users")
        );
    }

    [Fact]
    public async Task Anonymous_student_and_organizer_cannot_access_or_set_roles()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var studentId = await UserIdByEmailAsync(factory, DemoDataSeeder.StudentEmail);

        var anonymous = factory.CreateNoRedirectClient();
        var anonymousPage = await anonymous.GetAsync("/Admin/Users");
        Assert.Equal(HttpStatusCode.Redirect, anonymousPage.StatusCode);
        Assert.Contains("/Auth/Login", anonymousPage.Headers.Location!.OriginalString);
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
        Assert.Equal(HttpStatusCode.Redirect, anonymousPost.StatusCode);
        Assert.Contains("/Auth/Login", anonymousPost.Headers.Location!.OriginalString);

        var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var studentPage = await student.GetAsync("/Admin/Users");
        Assert.Equal(HttpStatusCode.Redirect, studentPage.StatusCode);
        Assert.Contains("/Auth/AccessDenied", studentPage.Headers.Location!.OriginalString);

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
        Assert.Equal(HttpStatusCode.Redirect, organizerPost.StatusCode);
        Assert.Contains("/Auth/AccessDenied", organizerPost.Headers.Location!.OriginalString);
        Assert.Equal(AppRoles.Student, await SingleRoleNameAsync(factory, studentId));
    }

    [Fact]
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

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(AppRoles.Student, await SingleRoleNameAsync(factory, studentId));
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
