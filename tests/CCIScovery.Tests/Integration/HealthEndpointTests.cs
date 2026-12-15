using System.Net;
using System.Text.Json;
using CCIScovery.Tests.Infrastructure;

namespace CCIScovery.Tests.Integration;

[TestFixture]
public sealed class HealthEndpointTests : IDisposable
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

    [Test]
    public async Task Health_returns_200_with_healthy_status_and_database_check()
    {
        var client = _factory.CreateNoRedirectClient();

        var response = await client.GetAsync("/health");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(json.RootElement.GetProperty("status").GetString(), Is.EqualTo("Healthy"));
        var database = json
            .RootElement.GetProperty("checks")
            .EnumerateArray()
            .Single(c => c.GetProperty("name").GetString() == "database");
        Assert.That(database.GetProperty("status").GetString(), Is.EqualTo("Healthy"));
    }

    [Test]
    public async Task Responses_include_baseline_security_headers()
    {
        var client = _factory.CreateNoRedirectClient();

        var response = await client.GetAsync("/health");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Headers.GetValues("X-Content-Type-Options").Single(), Is.EqualTo("nosniff"));
        Assert.That(response.Headers.GetValues("X-Frame-Options").Single(), Is.EqualTo("DENY"));
        Assert.That(response.Headers.GetValues("X-Permitted-Cross-Domain-Policies").Single(), Is.EqualTo("none"));
        Assert.That(
            response.Headers.GetValues("Referrer-Policy").Single(),
            Is.EqualTo("strict-origin-when-cross-origin")
        );
        var permissionsPolicy = response.Headers.GetValues("Permissions-Policy").Single();
        Assert.That(permissionsPolicy, Does.Contain("camera=()"));
        Assert.That(permissionsPolicy, Does.Contain("usb=()"));
        Assert.That(permissionsPolicy, Does.Not.Contain("browsing-topics"));
        Assert.That(response.Headers.Contains("Server"), Is.False);
        Assert.That(response.Headers.Contains("X-Powered-By"), Is.False);
        var csp = response.Headers.GetValues("Content-Security-Policy").Single();
        Assert.That(csp, Does.Contain("frame-src 'none'"));
        Assert.That(csp, Does.Contain("worker-src 'none'"));
        Assert.That(csp, Does.Contain("connect-src 'self'"));
    }
}
