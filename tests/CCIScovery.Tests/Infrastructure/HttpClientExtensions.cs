using System.Text.RegularExpressions;

namespace CCIScovery.Tests.Infrastructure;

public static partial class HttpClientExtensions
{
    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryToken();

    /// <summary>Loads a form page and returns its antiforgery token; the matching cookie stays in the client's cookie jar.</summary>
    public static async Task<string> GetAntiforgeryTokenAsync(this HttpClient client, string url)
    {
        var html = await client.GetStringAsync(url);
        var match = AntiforgeryToken().Match(html);
        Assert.True(match.Success, $"No antiforgery token found on {url}");
        return match.Groups[1].Value;
    }

    public static async Task<HttpResponseMessage> PostFormAsync(
        this HttpClient client,
        string url,
        IDictionary<string, string> fields,
        string? tokenFromPage = null
    )
    {
        var form = new Dictionary<string, string>(fields);
        if (tokenFromPage is not null)
        {
            form["__RequestVerificationToken"] = await client.GetAntiforgeryTokenAsync(tokenFromPage);
        }

        return await client.PostAsync(url, new FormUrlEncodedContent(form));
    }

    public static async Task<HttpResponseMessage> LoginAsync(this HttpClient client, string email, string password) =>
        await client.PostFormAsync(
            "/Auth/Login",
            new Dictionary<string, string> { ["Email"] = email, ["Password"] = password },
            tokenFromPage: "/Auth/Login"
        );

    public static bool IssuedAuthCookie(this HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var cookies)
        && cookies.Any(c =>
            (
                c.StartsWith(".CCIScovery.Auth=", StringComparison.Ordinal)
                || c.StartsWith("__Host-CCIScovery.Auth=", StringComparison.Ordinal)
                || c.StartsWith(".AspNetCore.Identity.Application=", StringComparison.Ordinal)
            ) && !c.Contains("expires=Thu, 01 Jan 1970", StringComparison.Ordinal)
        );
}
