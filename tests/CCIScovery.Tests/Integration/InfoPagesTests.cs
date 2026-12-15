using System.Net;
using CCIScovery.Tests.Infrastructure;

namespace CCIScovery.Tests.Integration;

[TestFixture]
public sealed class InfoPagesTests : IDisposable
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

    [TestCase("/Info/Privacy", "Privacy Notice")]
    [TestCase("/Info/Terms", "Terms of Service")]
    [TestCase("/Info/Faq", "Frequently Asked Questions")]
    [TestCase("/Info/Accessibility", "Accessibility Statement")]
    public async Task Trust_and_help_pages_are_publicly_accessible(string path, string expectedHeading)
    {
        using var client = _factory.CreateNoRedirectClient();

        using var response = await client.GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain(expectedHeading));
    }

    [Test]
    public async Task Home_page_footer_links_to_all_trust_and_help_pages()
    {
        using var client = _factory.CreateNoRedirectClient();

        var html = await client.GetStringAsync("/");

        Assert.That(html, Does.Contain("aria-label=\"Footer navigation\""));
        Assert.That(html, Does.Contain("/Info/Faq"));
        Assert.That(html, Does.Contain("/Info/Accessibility"));
        Assert.That(html, Does.Contain("/Info/Privacy"));
        Assert.That(html, Does.Contain("/Info/Terms"));
    }

    [TestCase("/Error/404", HttpStatusCode.NotFound, "HTTP 404", "Page or event not found")]
    [TestCase("/Error/500", HttpStatusCode.InternalServerError, "HTTP 500", "Unexpected server error")]
    public async Task Error_pages_render_formal_status_copy_without_leaking_internals(
        string path,
        HttpStatusCode expectedStatus,
        string expectedBadge,
        string expectedHeading
    )
    {
        using var client = _factory.CreateNoRedirectClient();

        using var response = await client.GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(expectedStatus));
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(html, Does.Contain(expectedBadge));
        Assert.That(html, Does.Contain(expectedHeading));
        Assert.That(html, Does.Not.Contain("StackTrace"));
    }
}
