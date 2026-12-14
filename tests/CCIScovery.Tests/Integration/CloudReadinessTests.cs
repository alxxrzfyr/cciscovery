using System.Net;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Integration;

public sealed class CloudReadinessTests
{
    [Fact]
    public async Task SeedOrganizations_populates_all_eight_ccis_organizations_without_demo_users_or_events()
    {
        using var factory = CCIScoveryWebApplicationFactory.CreateWithConfiguration(
            new Dictionary<string, string?> { ["Database:SeedOrganizations"] = "true" }
        );
        var client = factory.CreateNoRedirectClient();

        var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var orgs = await db.Organizations.AsNoTracking().ToListAsync();
        Assert.Equal(8, orgs.Count);
        Assert.Equal(7, orgs.Count(o => o.Status == OrganizationStatus.Verified));
        Assert.Equal(1, orgs.Count(o => o.Status == OrganizationStatus.Pending));
        Assert.Equal(0, await db.Users.CountAsync());
        Assert.Equal(0, await db.Events.CountAsync());

        // Calling EnsureOrganizationsAsync again must remain idempotent.
        await DemoDataSeeder.EnsureOrganizationsAsync(factory.Services);
        Assert.Equal(8, await db.Organizations.CountAsync());
    }

    [Fact]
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
        Assert.Equal(HttpStatusCode.Redirect, loginResponse.StatusCode);
        Assert.True(loginResponse.IssuedAuthCookie());

        var adminResponse = await client.GetAsync("/Admin");
        Assert.Equal(HttpStatusCode.OK, adminResponse.StatusCode);

        // Calling EnsureBootstrapAdminAsync a second time must not duplicate or fail.
        await DemoDataSeeder.EnsureBootstrapAdminAsync(factory.Services, email, password, "Cloud Administrator");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(1, await db.Users.CountAsync(u => u.Email == email));
    }

    [Fact]
    public async Task Partial_bootstrap_admin_configuration_skips_safely_without_creating_user()
    {
        using var factory = CCIScoveryWebApplicationFactory.CreateWithConfiguration(
            new Dictionary<string, string?> { ["Database:BootstrapAdminEmail"] = "partial@cciscovery.local" }
        );
        var client = factory.CreateNoRedirectClient();

        var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(0, await db.Users.CountAsync());
    }

    [Fact]
    public async Task Forwarded_https_header_returns_ok_without_redirect_loop()
    {
        using var factory = CCIScoveryWebApplicationFactory.CreateUnseeded();
        var client = factory.CreateNoRedirectClient();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("X-Forwarded-For", "203.0.113.10");

        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/Auth/Login")]
    [InlineData("/Auth/Register")]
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
        Assert.Equal(HttpStatusCode.PermanentRedirect, redirectResponse.StatusCode);
        Assert.Equal($"https://cciscovery.azurewebsites.net{path}", redirectResponse.Headers.Location?.OriginalString);

        using var httpsRequest = new HttpRequestMessage(HttpMethod.Get, path);
        httpsRequest.Headers.Host = "cciscovery.azurewebsites.net";
        httpsRequest.Headers.Add("X-Forwarded-Proto", "https");
        httpsRequest.Headers.Add("X-Forwarded-For", "203.0.113.10");

        using var okResponse = await client.SendAsync(httpsRequest);
        Assert.Equal(HttpStatusCode.OK, okResponse.StatusCode);
    }
}
