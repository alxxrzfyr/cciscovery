namespace CCIScovery.Web.Helpers;

/// <summary>Adds baseline browser security headers and Content Security Policy to every HTTP response.</summary>
public sealed class SecurityHeadersMiddleware(
    RequestDelegate next,
    IHostEnvironment environment,
    IConfiguration configuration
)
{
    private const string CspPolicy =
        "default-src 'self'; img-src 'self' data:; style-src 'self'; script-src 'self'; "
        + "font-src 'self'; form-action 'self'; frame-ancestors 'none'; base-uri 'self'; object-src 'none'";

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.TryAdd("X-Content-Type-Options", "nosniff");
            headers.TryAdd("X-Frame-Options", "DENY");
            headers.TryAdd("Referrer-Policy", "strict-origin-when-cross-origin");
            headers.TryAdd("Permissions-Policy", "camera=(), microphone=(), geolocation=()");
            headers.TryAdd("Cross-Origin-Opener-Policy", "same-origin");
            headers.TryAdd("Cross-Origin-Resource-Policy", "same-origin");

            var enforceInDev = configuration.GetValue("Security:ForceCspReportOnly", false);
            if (!environment.IsDevelopment() || enforceInDev)
            {
                headers.TryAdd("Content-Security-Policy-Report-Only", CspPolicy);
            }

            return Task.CompletedTask;
        });

        return next(context);
    }
}
