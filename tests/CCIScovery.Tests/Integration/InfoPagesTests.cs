using System.Net;
using CCIScovery.Tests.Infrastructure;

namespace CCIScovery.Tests.Integration;

public sealed class InfoPagesTests(CCIScoveryWebApplicationFactory factory)
    : IClassFixture<CCIScoveryWebApplicationFactory>
{
    [Theory]
    [InlineData("/Info/Privacy", "Privacy Notice")]
    [InlineData("/Info/Terms", "Terms of Service")]
    [InlineData("/Info/Faq", "Frequently Asked Questions")]
    [InlineData("/Info/Accessibility", "Accessibility Statement")]
    public async Task Trust_and_help_pages_are_publicly_accessible(string path, string expectedHeading)
    {
        using var client = factory.CreateNoRedirectClient();

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains(expectedHeading, html);
    }

    [Fact]
    public async Task Home_page_footer_links_to_all_trust_and_help_pages()
    {
        using var client = factory.CreateNoRedirectClient();

        var html = await client.GetStringAsync("/");

        Assert.Contains("aria-label=\"Footer navigation\"", html);
        Assert.Contains("/Info/Faq", html);
        Assert.Contains("/Info/Accessibility", html);
        Assert.Contains("/Info/Privacy", html);
        Assert.Contains("/Info/Terms", html);
    }

    [Theory]
    [InlineData("/Error/404", HttpStatusCode.NotFound, "HTTP 404", "Page or event not found")]
    [InlineData("/Error/500", HttpStatusCode.InternalServerError, "HTTP 500", "Unexpected server error")]
    public async Task Error_pages_render_formal_status_copy_without_leaking_internals(
        string path,
        HttpStatusCode expectedStatus,
        string expectedBadge,
        string expectedHeading
    )
    {
        using var client = factory.CreateNoRedirectClient();

        using var response = await client.GetAsync(path);

        Assert.Equal(expectedStatus, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains(expectedBadge, html);
        Assert.Contains(expectedHeading, html);
        Assert.DoesNotContain("StackTrace", html);
    }
}
