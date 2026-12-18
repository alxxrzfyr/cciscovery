using System.Net;
using System.Text.Json;
using CCIScovery.Tests.Infrastructure;
using CCIScovery.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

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

    [Test]
    public async Task Scan_emits_camera_self_permissions_policy_while_other_routes_keep_camera_disabled()
    {
        int eventId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            eventId = await db
                .Events.Where(e => e.Title == "AWS Cloud Practitioner Study Jam")
                .Select(e => e.EventId)
                .SingleAsync();
        }

        using var organizer = _factory.CreateNoRedirectClient();
        await organizer.LoginAsync(DemoDataSeeder.OrganizerEmail, DemoDataSeeder.OrganizerPassword);

        using var scanResponse = await organizer.GetAsync($"/Attendance/Scan/{eventId}");
        Assert.That(scanResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var scanPolicy = scanResponse.Headers.GetValues("Permissions-Policy").Single();
        Assert.That(scanPolicy, Does.Contain("camera=(self)"));
        Assert.That(scanPolicy, Does.Contain("microphone=()"));
        Assert.That(scanPolicy, Does.Contain("usb=()"));

        var scanCsp = scanResponse.Headers.GetValues("Content-Security-Policy").Single();
        Assert.That(scanCsp, Does.Contain("script-src 'self'"));
        Assert.That(scanCsp, Does.Contain("worker-src 'none'"));
        Assert.That(scanCsp, Does.Contain("connect-src 'self'"));

        using var healthResponse = await organizer.GetAsync("/health");
        Assert.That(healthResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var healthPolicy = healthResponse.Headers.GetValues("Permissions-Policy").Single();
        Assert.That(healthPolicy, Does.Contain("camera=()"));
        Assert.That(healthPolicy, Does.Not.Contain("camera=(self)"));

        using var manageResponse = await organizer.GetAsync("/Organizations/Manage");
        Assert.That(manageResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var managePolicy = manageResponse.Headers.GetValues("Permissions-Policy").Single();
        Assert.That(managePolicy, Does.Contain("camera=()"));
        Assert.That(managePolicy, Does.Not.Contain("camera=(self)"));

        using var anonymous = _factory.CreateNoRedirectClient();
        using var homeResponse = await anonymous.GetAsync("/");
        Assert.That(homeResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var homePolicy = homeResponse.Headers.GetValues("Permissions-Policy").Single();
        Assert.That(homePolicy, Does.Contain("camera=()"));
        Assert.That(homePolicy, Does.Not.Contain("camera=(self)"));
    }
}
