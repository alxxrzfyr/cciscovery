using System.Net;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

public sealed class AuthAndRbacTests(CCIScoveryWebApplicationFactory factory)
    : IClassFixture<CCIScoveryWebApplicationFactory>
{
    private static Dictionary<string, string> RegistrationFields(string email, string password = "Valid@Pass1") =>
        new()
        {
            ["FullName"] = "Test Student",
            ["Email"] = email,
            ["Password"] = password,
            ["ConfirmPassword"] = password,
            ["AcceptTerms"] = "true",
        };

    [Fact]
    public async Task Registering_creates_a_student_and_signs_in_even_if_a_role_is_submitted()
    {
        var client = factory.CreateNoRedirectClient();
        var fields = RegistrationFields("new.student@example.test");
        fields["Role"] = AppRoles.Administrator; // must be ignored

        var response = await client.PostFormAsync("/Auth/Register", fields, tokenFromPage: "/Auth/Register");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.True(response.IssuedAuthCookie());
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync("new.student@example.test");
        Assert.NotNull(user);
        Assert.True(await users.IsInRoleAsync(user, AppRoles.Student));
        Assert.False(await users.IsInRoleAsync(user, AppRoles.Administrator));
    }

    [Fact]
    public async Task Registering_with_an_existing_email_shows_an_error_and_does_not_sign_in()
    {
        var client = factory.CreateNoRedirectClient();

        var response = await client.PostFormAsync(
            "/Auth/Register",
            RegistrationFields(DemoDataSeeder.StudentEmail),
            tokenFromPage: "/Auth/Register"
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(
            "We could not create an account with those details",
            await response.Content.ReadAsStringAsync()
        );
        Assert.False(response.IssuedAuthCookie());
    }

    [Fact]
    public async Task Registering_with_a_weak_password_is_rejected()
    {
        var client = factory.CreateNoRedirectClient();

        var response = await client.PostFormAsync(
            "/Auth/Register",
            RegistrationFields("weak@example.test", "password"),
            tokenFromPage: "/Auth/Register"
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.IssuedAuthCookie());
    }

    [Fact]
    public async Task Login_with_correct_credentials_issues_the_auth_cookie()
    {
        var client = factory.CreateNoRedirectClient();

        var response = await client.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.True(response.IssuedAuthCookie());
    }

    [Fact]
    public async Task Login_with_a_wrong_password_shows_a_generic_error_and_no_cookie()
    {
        var client = factory.CreateNoRedirectClient();

        var response = await client.LoginAsync(DemoDataSeeder.StudentEmail, "Wrong@Pass1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Invalid email or password.", await response.Content.ReadAsStringAsync());
        Assert.False(response.IssuedAuthCookie());
    }

    [Fact]
    public async Task Login_never_redirects_to_an_external_return_url()
    {
        var client = factory.CreateNoRedirectClient();
        var token = await client.GetAntiforgeryTokenAsync("/Auth/Login");

        var response = await client.PostAsync(
            "/Auth/Login",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["Email"] = DemoDataSeeder.StudentEmail,
                    ["Password"] = DemoDataSeeder.StudentPassword,
                    ["ReturnUrl"] = "https://evil.example/phish",
                    ["__RequestVerificationToken"] = token,
                }
            )
        );

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.DoesNotContain("evil.example", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Posting_the_login_form_without_an_antiforgery_token_is_rejected()
    {
        var client = factory.CreateNoRedirectClient();

        var response = await client.PostAsync(
            "/Auth/Login",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["Email"] = DemoDataSeeder.StudentEmail,
                    ["Password"] = DemoDataSeeder.StudentPassword,
                }
            )
        );

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Anonymous_visitor_is_redirected_to_login_for_the_admin_page()
    {
        var response = await factory.CreateNoRedirectClient().GetAsync("/Admin");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Auth/Login", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Student_is_denied_the_admin_page_with_403()
    {
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        var redirect = await client.GetAsync("/Admin");
        Assert.Equal(HttpStatusCode.Redirect, redirect.StatusCode);
        Assert.Contains("/Auth/AccessDenied", redirect.Headers.Location!.OriginalString);

        var denied = await client.GetAsync(redirect.Headers.Location);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task Student_is_denied_the_organizer_workspace()
    {
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        var response = await client.GetAsync("/Organizations/Manage");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Auth/AccessDenied", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Administrator_can_open_the_admin_dashboard()
    {
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);

        var response = await client.GetAsync("/Admin");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Admin dashboard", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Organization_representative_can_open_the_workspace_but_not_the_admin_page()
    {
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        var workspace = await client.GetAsync("/Organizations/Manage");
        Assert.Equal(HttpStatusCode.OK, workspace.StatusCode);
        Assert.Contains("AWS Cloud Club", await workspace.Content.ReadAsStringAsync());

        var admin = await client.GetAsync("/Admin");
        Assert.Equal(HttpStatusCode.Redirect, admin.StatusCode);
        Assert.Contains("/Auth/AccessDenied", admin.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Public_registration_succeeds_even_when_demo_seeding_is_disabled()
    {
        using var unseededFactory = CCIScoveryWebApplicationFactory.CreateUnseeded();
        var client = unseededFactory.CreateNoRedirectClient();

        var response = await client.PostFormAsync(
            "/Auth/Register",
            RegistrationFields("prod.student@example.test"),
            tokenFromPage: "/Auth/Register"
        );

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.True(response.IssuedAuthCookie());

        using var scope = unseededFactory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync("prod.student@example.test");
        Assert.NotNull(user);
        Assert.True(await users.IsInRoleAsync(user, AppRoles.Student));
    }

    [Fact]
    public async Task Register_requires_accepting_terms_and_privacy()
    {
        var client = factory.CreateNoRedirectClient();
        var fields = RegistrationFields("no.terms@example.test");
        fields.Remove("AcceptTerms");

        var response = await client.PostFormAsync("/Auth/Register", fields, tokenFromPage: "/Auth/Register");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.IssuedAuthCookie());
        Assert.Contains(
            "You must agree to the Terms of Service and Privacy Notice.",
            await response.Content.ReadAsStringAsync()
        );

        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await users.FindByEmailAsync("no.terms@example.test"));
    }

    [Fact]
    public async Task Admin_login_with_student_event_return_url_redirects_to_admin_dashboard()
    {
        var client = factory.CreateNoRedirectClient();
        var token = await client.GetAntiforgeryTokenAsync("/Auth/Login?returnUrl=%2FEvents%2FDetails%2F1");

        using var response = await client.PostAsync(
            "/Auth/Login?returnUrl=%2FEvents%2FDetails%2F1",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["Email"] = DemoDataSeeder.AdminEmail,
                    ["Password"] = DemoDataSeeder.AdminPassword,
                    ["ReturnUrl"] = "/Events/Details/1",
                    ["__RequestVerificationToken"] = token,
                }
            )
        );

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.True(response.IssuedAuthCookie());
        Assert.Equal("/Admin", response.Headers.Location!.OriginalString);

        using var dashboard = await client.GetAsync(response.Headers.Location);
        Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);
    }

    [Fact]
    public async Task Signed_in_admin_requesting_login_with_self_referential_return_url_redirects_to_admin()
    {
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);

        using var response = await client.GetAsync("/Auth/Login?returnUrl=/Auth/Login");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Admin", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Signed_in_admin_requesting_root_with_query_string_redirects_to_admin()
    {
        var client = factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);

        using var response = await client.GetAsync("/?utm_source=test");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Admin", response.Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword, "/Profile", "/Profile")]
    [InlineData(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword, "/Admin", "/Events")]
    [InlineData(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword, "/EventsFake", "/Events")]
    [InlineData(
        DemoDataSeeder.OrganizerEmail,
        DemoDataSeeder.OrganizerPassword,
        "/Organizations/Profile",
        "/Organizations/Profile"
    )]
    [InlineData(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword, "/Events", "/Organizations/Manage")]
    [InlineData(
        DemoDataSeeder.OrganizerEmail,
        DemoDataSeeder.OrganizerPassword,
        "/OrganizationsEvil",
        "/Organizations/Manage"
    )]
    [InlineData(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword, "/Admin/Users", "/Admin/Users")]
    [InlineData(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword, "/AdminEvil", "/Admin")]
    public async Task Login_filters_return_urls_by_role_and_prefix_boundary(
        string email,
        string password,
        string returnUrl,
        string expectedLocation
    )
    {
        var client = factory.CreateNoRedirectClient();
        var encoded = Uri.EscapeDataString(returnUrl);
        var token = await client.GetAntiforgeryTokenAsync($"/Auth/Login?returnUrl={encoded}");

        using var response = await client.PostAsync(
            $"/Auth/Login?returnUrl={encoded}",
            new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["Email"] = email,
                    ["Password"] = password,
                    ["ReturnUrl"] = returnUrl,
                    ["__RequestVerificationToken"] = token,
                }
            )
        );

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(expectedLocation, response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Direct_error_page_request_returns_internal_server_error_status()
    {
        var client = factory.CreateNoRedirectClient();

        using var response = await client.GetAsync("/Error");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }
}
