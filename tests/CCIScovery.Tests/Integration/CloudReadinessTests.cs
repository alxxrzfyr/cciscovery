using System.Net;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

[TestFixture]
public sealed class CloudReadinessTests
{
    [Test]
    public async Task SeedOrganizations_populates_all_eight_ccis_organizations_without_demo_users_or_events()
    {
        using var factory = CCIScoveryWebApplicationFactory.CreateWithConfiguration(
            new Dictionary<string, string?> { ["Database:SeedOrganizations"] = "true" }
        );
        var client = factory.CreateNoRedirectClient();

        var response = await client.GetAsync("/health");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var orgs = await db.Organizations.AsNoTracking().ToListAsync();
        Assert.That(orgs.Count, Is.EqualTo(8));
        Assert.That(orgs.Count(o => o.Status == OrganizationStatus.Verified), Is.EqualTo(7));
        Assert.That(orgs.Count(o => o.Status == OrganizationStatus.Pending), Is.EqualTo(1));
        Assert.That(await db.Users.CountAsync(), Is.EqualTo(0));
        Assert.That(await db.Events.CountAsync(), Is.EqualTo(0));

        // Calling EnsureOrganizationsAsync again must remain idempotent.
        await DemoDataSeeder.EnsureOrganizationsAsync(factory.Services);
        Assert.That(await db.Organizations.CountAsync(), Is.EqualTo(8));
    }

    [Test]
    public async Task BootstrapAdmin_creates_administrator_that_can_sign_in_and_is_idempotent()
    {
        const string email = "cloud.admin@cciscovery.local";
        const string password = "CloudAdmin@2026!";

        using var factory = CCIScoveryWebApplicationFactory.CreateWithConfiguration(
            new Dictionary<string, string?>
            {
                ["Database:BootstrapAdminEmail"] = email,
                ["Database:BootstrapAdminPassword"] = password,
                ["Database:BootstrapAdminFullName"] = "Cloud Administrator",
            }
        );
        var client = factory.CreateNoRedirectClient();

        var loginResponse = await client.LoginAsync(email, password);
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(loginResponse.IssuedAuthCookie(), Is.True);

        var adminResponse = await client.GetAsync("/Admin");
        Assert.That(adminResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Calling EnsureBootstrapAdminAsync a second time must not duplicate or fail.
        await DemoDataSeeder.EnsureBootstrapAdminAsync(factory.Services, email, password, "Cloud Administrator");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.That(await db.Users.CountAsync(u => u.Email == email), Is.EqualTo(1));
    }

    [Test]
    public async Task Partial_bootstrap_admin_configuration_skips_safely_without_creating_user()
    {
        using var factory = CCIScoveryWebApplicationFactory.CreateWithConfiguration(
            new Dictionary<string, string?> { ["Database:BootstrapAdminEmail"] = "partial@cciscovery.local" }
        );
        var client = factory.CreateNoRedirectClient();

        var response = await client.GetAsync("/health");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.That(await db.Users.CountAsync(), Is.EqualTo(0));
    }

    [Test]
    public async Task Azure_assigned_website_hostname_is_allowed_without_explicit_AllowedHosts_override()
    {
        using var factory = CCIScoveryWebApplicationFactory.CreateWithConfiguration(
            new Dictionary<string, string?> { ["WEBSITE_HOSTNAME"] = "cciscovery-smoke.azurewebsites.net" }
        );
        using var client = factory.CreateNoRedirectClient();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Host = "cciscovery-smoke.azurewebsites.net";
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("X-Forwarded-For", "203.0.113.10");

        using var response = await client.SendAsync(request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var rejectedRequest = new HttpRequestMessage(HttpMethod.Get, "/health");
        rejectedRequest.Headers.Host = "untrusted.example.com";
        rejectedRequest.Headers.Add("X-Forwarded-Proto", "https");
        rejectedRequest.Headers.Add("X-Forwarded-For", "203.0.113.10");

        using var rejectedResponse = await client.SendAsync(rejectedRequest);
        Assert.That(rejectedResponse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Forwarded_https_header_returns_ok_without_redirect_loop()
    {
        using var factory = CCIScoveryWebApplicationFactory.CreateUnseeded();
        var client = factory.CreateNoRedirectClient();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("X-Forwarded-For", "203.0.113.10");

        var response = await client.SendAsync(request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [TestCase("/Auth/Login")]
    [TestCase("/Auth/Register")]
    public async Task Forwarded_http_request_on_public_host_redirects_to_https_before_antiforgery(string path)
    {
        using var factory = CCIScoveryWebApplicationFactory.CreateWithConfiguration(
            new Dictionary<string, string?>
            {
                ["Security:ForceHttpsRedirection"] = "true",
                ["Security:TrustAllForwardedHeaders"] = "true",
                ["AllowedHosts"] = "localhost;cciscovery.azurewebsites.net",
            }
        );
        using var client = factory.CreateNoRedirectClient();

        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, path);
        httpRequest.Headers.Host = "cciscovery.azurewebsites.net";
        httpRequest.Headers.Add("X-Forwarded-Proto", "http");
        httpRequest.Headers.Add("X-Forwarded-For", "203.0.113.10");

        using var redirectResponse = await client.SendAsync(httpRequest);
        Assert.That(redirectResponse.StatusCode, Is.EqualTo(HttpStatusCode.PermanentRedirect));
        Assert.That(
            redirectResponse.Headers.Location?.OriginalString,
            Is.EqualTo($"https://cciscovery.azurewebsites.net{path}")
        );

        using var httpsRequest = new HttpRequestMessage(HttpMethod.Get, path);
        httpsRequest.Headers.Host = "cciscovery.azurewebsites.net";
        httpsRequest.Headers.Add("X-Forwarded-Proto", "https");
        httpsRequest.Headers.Add("X-Forwarded-For", "203.0.113.10");

        using var okResponse = await client.SendAsync(httpsRequest);
        Assert.That(okResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }
}
