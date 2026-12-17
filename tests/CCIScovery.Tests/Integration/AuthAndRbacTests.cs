using System.Net;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

[TestFixture]
public sealed class AuthAndRbacTests : IDisposable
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

    private static Dictionary<string, string> RegistrationFields(string email, string password = "Valid@Pass1") =>
        new()
        {
            ["FullName"] = "Test Student",
            ["Email"] = email,
            ["Password"] = password,
            ["ConfirmPassword"] = password,
            ["AcceptTerms"] = "true",
        };

    [Test]
    public async Task Registering_creates_a_student_and_signs_in_even_if_a_role_is_submitted()
    {
        var client = _factory.CreateNoRedirectClient();
        var fields = RegistrationFields("new.student@example.test");
        fields["Role"] = AppRoles.Administrator; // must be ignored

        var response = await client.PostFormAsync("/Auth/Register", fields, tokenFromPage: "/Auth/Register");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.IssuedAuthCookie(), Is.True);
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync("new.student@example.test");
        Assert.That(user, Is.Not.Null);
        Assert.That(await users.IsInRoleAsync(user, AppRoles.Student), Is.True);
        Assert.That(await users.IsInRoleAsync(user, AppRoles.Administrator), Is.False);
    }

    [Test]
    public async Task Registering_with_an_existing_email_shows_an_error_and_does_not_sign_in()
    {
        var client = _factory.CreateNoRedirectClient();

        var response = await client.PostFormAsync(
            "/Auth/Register",
            RegistrationFields(DemoDataSeeder.StudentEmail),
            tokenFromPage: "/Auth/Register"
        );

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(
            await response.Content.ReadAsStringAsync(),
            Does.Contain("We could not create an account with those details")
        );
        Assert.That(response.IssuedAuthCookie(), Is.False);
    }

    [Test]
    public async Task Registering_with_a_weak_password_is_rejected()
    {
        var client = _factory.CreateNoRedirectClient();

        var response = await client.PostFormAsync(
            "/Auth/Register",
            RegistrationFields("weak@example.test", "password"),
            tokenFromPage: "/Auth/Register"
        );

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.IssuedAuthCookie(), Is.False);
    }

    [Test]
    public async Task Login_with_correct_credentials_issues_the_auth_cookie()
    {
        var client = _factory.CreateNoRedirectClient();

        var response = await client.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.IssuedAuthCookie(), Is.True);
    }

    [Test]
    public async Task Login_with_a_wrong_password_shows_a_generic_error_and_no_cookie()
    {
        var client = _factory.CreateNoRedirectClient();

        var response = await client.LoginAsync(DemoDataSeeder.StudentEmail, "Wrong@Pass1");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("Invalid email or password."));
        Assert.That(response.IssuedAuthCookie(), Is.False);
    }

    [Test]
    public async Task Login_never_redirects_to_an_external_return_url()
    {
        var client = _factory.CreateNoRedirectClient();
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

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Does.Not.Contain("evil.example"));
    }

    [Test]
    public async Task Posting_the_login_form_without_an_antiforgery_token_is_rejected()
    {
        var client = _factory.CreateNoRedirectClient();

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

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Anonymous_visitor_is_redirected_to_login_for_the_admin_page()
    {
        var response = await _factory.CreateNoRedirectClient().GetAsync("/Admin");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Does.Contain("/Auth/Login"));
    }

    [Test]
    public async Task Student_is_denied_the_admin_page_with_403()
    {
        var client = _factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        var redirect = await client.GetAsync("/Admin");
        Assert.That(redirect.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(redirect.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));

        var denied = await client.GetAsync(redirect.Headers.Location);
        Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Student_is_denied_the_organizer_workspace()
    {
        var client = _factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword);

        var response = await client.GetAsync("/Organizations/Manage");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));
    }

    [Test]
    public async Task Administrator_can_open_the_admin_dashboard()
    {
        var client = _factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);

        var response = await client.GetAsync("/Admin");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("Admin dashboard"));
    }

    [Test]
    public async Task Organization_representative_can_open_the_workspace_but_not_the_admin_page()
    {
        var client = _factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        var workspace = await client.GetAsync("/Organizations/Manage");
        Assert.That(workspace.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await workspace.Content.ReadAsStringAsync(), Does.Contain("AWS Cloud Club"));

        var admin = await client.GetAsync("/Admin");
        Assert.That(admin.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(admin.Headers.Location!.OriginalString, Does.Contain("/Auth/AccessDenied"));
    }

    [Test]
    public async Task Public_registration_succeeds_even_when_demo_seeding_is_disabled()
    {
        using var unseededFactory = CCIScoveryWebApplicationFactory.CreateUnseeded();
        var client = unseededFactory.CreateNoRedirectClient();

        var response = await client.PostFormAsync(
            "/Auth/Register",
            RegistrationFields("prod.student@example.test"),
            tokenFromPage: "/Auth/Register"
        );

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.IssuedAuthCookie(), Is.True);

        using var scope = unseededFactory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync("prod.student@example.test");
        Assert.That(user, Is.Not.Null);
        Assert.That(await users.IsInRoleAsync(user, AppRoles.Student), Is.True);
    }

    [Test]
    public async Task Register_requires_accepting_terms_and_privacy()
    {
        var client = _factory.CreateNoRedirectClient();
        var fields = RegistrationFields("no.terms@example.test");
        fields.Remove("AcceptTerms");

        var response = await client.PostFormAsync("/Auth/Register", fields, tokenFromPage: "/Auth/Register");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.IssuedAuthCookie(), Is.False);
        Assert.That(
            await response.Content.ReadAsStringAsync(),
            Does.Contain("You must agree to the Terms of Service and Privacy Notice.")
        );

        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.That(await users.FindByEmailAsync("no.terms@example.test"), Is.Null);
    }

    [TestCase("/Auth/Register")]
    [TestCase("/Auth/RegisterOrganization")]
    public async Task Registration_pages_emit_mustbetrue_client_validation_instead_of_range(string path)
    {
        var client = _factory.CreateNoRedirectClient();
        var html = await client.GetStringAsync(path);

        Assert.That(
            html,
            Does.Contain("data-val-mustbetrue=\"You must agree to the Terms of Service and Privacy Notice.\"")
        );
        Assert.That(html, Does.Not.Contain("data-val-range="));
    }

    [Test]
    public async Task Admin_login_with_student_event_return_url_redirects_to_admin_dashboard()
    {
        var client = _factory.CreateNoRedirectClient();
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

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.IssuedAuthCookie(), Is.True);
        Assert.That(response.Headers.Location!.OriginalString, Is.EqualTo("/Admin"));

        using var dashboard = await client.GetAsync(response.Headers.Location);
        Assert.That(dashboard.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Signed_in_admin_requesting_login_with_self_referential_return_url_redirects_to_admin()
    {
        var client = _factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);

        using var response = await client.GetAsync("/Auth/Login?returnUrl=/Auth/Login");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Is.EqualTo("/Admin"));
    }

    [Test]
    public async Task Signed_in_admin_requesting_root_with_query_string_redirects_to_admin()
    {
        var client = _factory.CreateNoRedirectClient();
        await client.LoginAsync(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword);

        using var response = await client.GetAsync("/?utm_source=test");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Is.EqualTo("/Admin"));
    }

    [TestCase(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword, "/Profile", "/Profile")]
    [TestCase(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword, "/Admin", "/Events")]
    [TestCase(DemoDataSeeder.StudentEmail, DemoDataSeeder.StudentPassword, "/EventsFake", "/Events")]
    [TestCase(
        DemoDataSeeder.OrganizerEmail,
        DemoDataSeeder.OrganizerPassword,
        "/Organizations/Profile",
        "/Organizations/Profile"
    )]
    [TestCase(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword, "/Events", "/Organizations/Manage")]
    [TestCase(
        DemoDataSeeder.OrganizerEmail,
        DemoDataSeeder.OrganizerPassword,
        "/OrganizationsEvil",
        "/Organizations/Manage"
    )]
    [TestCase(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword, "/Admin/Users", "/Admin/Users")]
    [TestCase(DemoDataSeeder.AdminEmail, DemoDataSeeder.AdminPassword, "/AdminEvil", "/Admin")]
    public async Task Login_filters_return_urls_by_role_and_prefix_boundary(
        string email,
        string password,
        string returnUrl,
        string expectedLocation
    )
    {
        var client = _factory.CreateNoRedirectClient();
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

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Is.EqualTo(expectedLocation));
    }

    [Test]
    public async Task Direct_error_page_request_returns_internal_server_error_status()
    {
        var client = _factory.CreateNoRedirectClient();

        using var response = await client.GetAsync("/Error");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
    }

    [Test]
    public async Task Register_pages_emit_mustbetrue_and_login_trims_padded_email()
    {
        var studentRegHtml = await _factory.CreateNoRedirectClient().GetStringAsync("/Auth/Register");
        Assert.That(studentRegHtml, Does.Contain("data-val-mustbetrue"));
        Assert.That(studentRegHtml, Does.Not.Contain("data-val-range"));

        var orgRegHtml = await _factory.CreateNoRedirectClient().GetStringAsync("/Auth/RegisterOrganization");
        Assert.That(orgRegHtml, Does.Contain("data-val-mustbetrue"));
        Assert.That(orgRegHtml, Does.Not.Contain("data-val-range"));

        var client = _factory.CreateNoRedirectClient();
        using var response = await client.LoginAsync(
            $"  {DemoDataSeeder.StudentEmail.ToUpperInvariant()}  ",
            DemoDataSeeder.StudentPassword
        );
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.IssuedAuthCookie(), Is.True);
    }
}
