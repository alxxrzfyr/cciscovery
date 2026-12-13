using System.Net;
using System.Text.Json;
using CCIScovery.Tests.Infrastructure;

namespace CCIScovery.Tests.Integration;

public sealed class HealthEndpointTests(CCIScoveryWebApplicationFactory factory)
    : IClassFixture<CCIScoveryWebApplicationFactory>
{
    [Fact]
    public async Task Health_returns_200_with_healthy_status_and_database_check()
    {
        var client = factory.CreateNoRedirectClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Healthy", json.RootElement.GetProperty("status").GetString());
        var database = json
            .RootElement.GetProperty("checks")
            .EnumerateArray()
            .Single(c => c.GetProperty("name").GetString() == "database");
        Assert.Equal("Healthy", database.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Responses_include_baseline_security_headers()
    {
        var client = factory.CreateNoRedirectClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("none", response.Headers.GetValues("X-Permitted-Cross-Domain-Policies").Single());
        Assert.Equal("strict-origin-when-cross-origin", response.Headers.GetValues("Referrer-Policy").Single());
        var permissionsPolicy = response.Headers.GetValues("Permissions-Policy").Single();
        Assert.Contains("camera=()", permissionsPolicy, StringComparison.Ordinal);
        Assert.Contains("usb=()", permissionsPolicy, StringComparison.Ordinal);
        Assert.DoesNotContain("browsing-topics", permissionsPolicy, StringComparison.Ordinal);
        Assert.False(response.Headers.Contains("Server"));
        Assert.False(response.Headers.Contains("X-Powered-By"));
        var csp = response.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("frame-src 'none'", csp, StringComparison.Ordinal);
        Assert.Contains("worker-src 'none'", csp, StringComparison.Ordinal);
        Assert.Contains("connect-src 'self'", csp, StringComparison.Ordinal);
    }
}
