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

    [Fact]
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

        Assert.Contains("Approved events", all);
        Assert.Contains(DemoDataSeeder.FullEventTitle, all);
        Assert.Contains("AE Past Approved", all);
        Assert.Contains($"/Admin/Events/Details/{pastId}", all);

        using var detailsResponse = await client.GetAsync($"/Admin/Events/Details/{pastId}");
        Assert.Equal(HttpStatusCode.OK, detailsResponse.StatusCode);
        var detailsHtml = await detailsResponse.Content.ReadAsStringAsync();
        Assert.Contains("AE Past Approved", detailsHtml);
        Assert.Contains("Event used to verify the administrator approved events view.", detailsHtml);
        Assert.True(
            all.IndexOf(DemoDataSeeder.FullEventTitle, StringComparison.Ordinal)
                < all.IndexOf("AE Past Approved", StringComparison.Ordinal),
            "Upcoming approved events should be listed before past ones."
        );
        Assert.True(
            all.IndexOf("AE Past Approved", StringComparison.Ordinal)
                < all.IndexOf("AE Older Past Approved", StringComparison.Ordinal),
            "Past events should be listed most recent first."
        );
        foreach (var html in new[] { allExplicit, unknownScope })
        {
            Assert.Contains(DemoDataSeeder.FullEventTitle, html);
            Assert.Contains("AE Past Approved", html);
            Assert.Contains("AE Older Past Approved", html);
        }

        Assert.Contains(DemoDataSeeder.FullEventTitle, upcoming);
        Assert.DoesNotContain("AE Past Approved", upcoming);
        Assert.DoesNotContain("AE Older Past Approved", upcoming);

        Assert.Contains("AE Past Approved", past);
        Assert.Contains("AE Older Past Approved", past);
        Assert.DoesNotContain(DemoDataSeeder.FullEventTitle, past);
    }

    [Fact]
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

            Assert.DoesNotContain(DemoDataSeeder.PendingEventTitle, html);
            foreach (var title in hidden)
            {
                Assert.DoesNotContain(title, html);
            }
        }

        Assert.Contains("AE Visible Past Approved", await GetHtmlAsync(client, "/Admin/Events/Approved?scope=past"));
    }

    [Fact]
    public async Task Returned_event_does_not_appear_in_approved_events_but_approved_event_does()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var eventId = await EventIdByTitleAsync(factory, DemoDataSeeder.PendingEventTitle);

        Assert.DoesNotContain(DemoDataSeeder.PendingEventTitle, await GetHtmlAsync(client, "/Admin/Events/Approved"));

        var returned = await client.PostFormAsync(
            $"/Admin/Events/Return/{eventId}",
            new Dictionary<string, string> { ["reason"] = "Please add a venue map." },
            tokenFromPage: "/Admin/Events/Pending"
        );
        Assert.Equal(HttpStatusCode.Redirect, returned.StatusCode);
        Assert.DoesNotContain(DemoDataSeeder.PendingEventTitle, await GetHtmlAsync(client, "/Admin/Events/Approved"));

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
        Assert.Equal(HttpStatusCode.Redirect, approve.StatusCode);
        Assert.Contains("AE Late Approval", await GetHtmlAsync(client, "/Admin/Events/Approved?scope=upcoming"));
    }

    [Fact]
    public async Task Admin_dashboard_and_navigation_link_to_approved_events()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);

        var html = await GetHtmlAsync(client, "/Admin");

        Assert.Contains("href=\"/Admin/Events/Approved\"", html);
        Assert.Contains("href=\"/Admin/Events/Pending\"", html);
    }

    [Fact]
    public async Task Anonymous_student_and_organizer_cannot_access_approved_events()
    {
        using var factory = new CCIScoveryWebApplicationFactory();

        var anonymous = factory.CreateNoRedirectClient();
        var anonymousPage = await anonymous.GetAsync("/Admin/Events/Approved");
        Assert.Equal(HttpStatusCode.Redirect, anonymousPage.StatusCode);
        Assert.Contains("/Auth/Login", anonymousPage.Headers.Location!.OriginalString);

        var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        var studentPage = await student.GetAsync("/Admin/Events/Approved?scope=past");
        Assert.Equal(HttpStatusCode.Redirect, studentPage.StatusCode);
        Assert.Contains("/Auth/AccessDenied", studentPage.Headers.Location!.OriginalString);

        var organizer = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        var organizerPage = await organizer.GetAsync("/Admin/Events/Approved");
        Assert.Equal(HttpStatusCode.Redirect, organizerPage.StatusCode);
        Assert.Contains("/Auth/AccessDenied", organizerPage.Headers.Location!.OriginalString);
    }

    [Fact]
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

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Admin/Users", response.Headers.Location!.OriginalString);
        Assert.Equal(AppRoles.Administrator, await SingleRoleNameAsync(factory, adminId));

        var usersHtml = await GetHtmlAsync(client, "/Admin/Users");
        Assert.Contains("No role changes were needed.", usersHtml);

        using var dashboard = await client.GetAsync("/Admin");
        Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);
        Assert.Contains("Admin dashboard", await dashboard.Content.ReadAsStringAsync());
    }

    [Fact]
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
        Assert.Equal(HttpStatusCode.Redirect, pastResponse.StatusCode);
        Assert.Equal(EventStatus.PendingApproval, await EventStatusByIdAsync(factory, pastPendingId));
        Assert.Contains(
            "This event has already ended and cannot be approved.",
            await GetHtmlAsync(client, "/Admin/Events/Pending")
        );

        using var pendingOrgResponse = await client.PostFormAsync(
            $"/Admin/Events/Approve/{pendingOrgEventId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Events/Pending"
        );
        Assert.Equal(HttpStatusCode.Redirect, pendingOrgResponse.StatusCode);
        Assert.Equal(EventStatus.PendingApproval, await EventStatusByIdAsync(factory, pendingOrgEventId));
        Assert.Contains(
            "Only events from verified organizations can be approved.",
            await GetHtmlAsync(client, "/Admin/Events/Pending")
        );

        using var suspendedOrgResponse = await client.PostFormAsync(
            $"/Admin/Events/Approve/{suspendedOrgEventId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Events/Pending"
        );
        Assert.Equal(HttpStatusCode.Redirect, suspendedOrgResponse.StatusCode);
        Assert.Equal(EventStatus.PendingApproval, await EventStatusByIdAsync(factory, suspendedOrgEventId));
        Assert.Contains(
            "Only events from verified organizations can be approved.",
            await GetHtmlAsync(client, "/Admin/Events/Pending")
        );
    }

    [Fact]
    public async Task EventDetails_enforces_404_moderation_actions_and_returnScope_normalization()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/Admin/Events/Details/2147483647")).StatusCode);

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
        Assert.Contains($"/Admin/Events/Approve/{pendingId}", pendingHtml);
        Assert.Contains($"/Admin/Events/Return/{pendingId}", pendingHtml);
        Assert.Contains("href=\"/Admin/Events/Pending\"", pendingHtml);

        var draftHtml = await GetHtmlAsync(admin, $"/Admin/Events/Details/{draftId}?returnScope=upcoming");
        Assert.DoesNotContain($"/Admin/Events/Approve/{draftId}", draftHtml);
        Assert.DoesNotContain($"/Admin/Events/Return/{draftId}", draftHtml);
        Assert.Contains("Read-only administrator view", draftHtml);
        Assert.Contains("href=\"/Admin/Events/Approved?scope=upcoming\"", draftHtml);

        // Unknown / malicious returnScope falls back safely.
        var evilHtml = await GetHtmlAsync(admin, $"/Admin/Events/Details/{draftId}?returnScope=https://evil.example");
        Assert.DoesNotContain("evil.example", evilHtml);
        Assert.Contains("href=\"/Admin/Events/Approved\"", evilHtml);
    }

    [Fact]
    public async Task Administrator_can_reject_a_pending_organization_and_cannot_reject_non_pending_or_missing()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        using var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        var pendingId = await OrganizationIdByShortCodeAsync(factory, "CNCP");
        var verifiedId = await OrganizationIdByShortCodeAsync(factory, "AWSCC");

        var initialHtml = await GetHtmlAsync(client, "/Admin/Organizations");
        Assert.Contains($"/Admin/Organizations/Reject/{pendingId}", initialHtml);
        Assert.DoesNotContain($"/Admin/Organizations/Reject/{verifiedId}", initialHtml);

        using var rejectPending = await client.PostFormAsync(
            $"/Admin/Organizations/Reject/{pendingId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Organizations"
        );
        Assert.Equal(HttpStatusCode.Redirect, rejectPending.StatusCode);
        Assert.Contains("/Admin/Organizations", rejectPending.Headers.Location!.OriginalString);
        Assert.Equal(OrganizationStatus.Suspended, await OrganizationStatusByIdAsync(factory, pendingId));

        var afterRejectHtml = await GetHtmlAsync(client, "/Admin/Organizations");
        Assert.Contains("Organization rejected.", afterRejectHtml);
        Assert.DoesNotContain($"/Admin/Organizations/Reject/{pendingId}", afterRejectHtml);
        Assert.DoesNotContain($"/Admin/Organizations/Verify/{pendingId}", afterRejectHtml);

        using var rejectVerified = await client.PostFormAsync(
            $"/Admin/Organizations/Reject/{verifiedId}",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Organizations"
        );
        Assert.Equal(HttpStatusCode.Redirect, rejectVerified.StatusCode);
        Assert.Contains("/Admin/Organizations", rejectVerified.Headers.Location!.OriginalString);
        Assert.Equal(OrganizationStatus.Verified, await OrganizationStatusByIdAsync(factory, verifiedId));
        Assert.Contains(
            "Only pending organizations can be rejected.",
            await GetHtmlAsync(client, "/Admin/Organizations")
        );

        using var rejectMissing = await client.PostFormAsync(
            "/Admin/Organizations/Reject/2147483647",
            new Dictionary<string, string>(),
            tokenFromPage: "/Admin/Organizations"
        );
        Assert.Equal(HttpStatusCode.NotFound, rejectMissing.StatusCode);
    }

    [Fact]
    public async Task Anonymous_student_organizer_and_missing_antiforgery_cannot_reject_organizations()
    {
        using var factory = new CCIScoveryWebApplicationFactory();
        var pendingId = await OrganizationIdByShortCodeAsync(factory, "CNCP");

        using var anonymous = factory.CreateNoRedirectClient();
        using var anonymousPost = await anonymous.PostAsync(
            $"/Admin/Organizations/Reject/{pendingId}",
            new FormUrlEncodedContent(new Dictionary<string, string>())
        );
        Assert.Equal(HttpStatusCode.Redirect, anonymousPost.StatusCode);
        Assert.Contains("/Auth/Login", anonymousPost.Headers.Location!.OriginalString);

        using var student = factory.CreateNoRedirectClient();
        await student.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);
        using var studentPost = await student.PostAsync(
            $"/Admin/Organizations/Reject/{pendingId}",
            new FormUrlEncodedContent(new Dictionary<string, string>())
        );
        Assert.Equal(HttpStatusCode.Redirect, studentPost.StatusCode);
        Assert.Contains("/Auth/AccessDenied", studentPost.Headers.Location!.OriginalString);

        using var organizer = factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);
        using var organizerPost = await organizer.PostAsync(
            $"/Admin/Organizations/Reject/{pendingId}",
            new FormUrlEncodedContent(new Dictionary<string, string>())
        );
        Assert.Equal(HttpStatusCode.Redirect, organizerPost.StatusCode);
        Assert.Contains("/Auth/AccessDenied", organizerPost.Headers.Location!.OriginalString);

        using var admin = factory.CreateNoRedirectClient();
        await admin.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);
        using var missingTokenPost = await admin.PostFormAsync(
            $"/Admin/Organizations/Reject/{pendingId}",
            new Dictionary<string, string>()
        );
        Assert.Equal(HttpStatusCode.BadRequest, missingTokenPost.StatusCode);

        Assert.Equal(OrganizationStatus.Pending, await OrganizationStatusByIdAsync(factory, pendingId));
    }

    private static async Task<string> GetHtmlAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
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
