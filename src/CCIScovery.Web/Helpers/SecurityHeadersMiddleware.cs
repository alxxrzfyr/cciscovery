namespace CCIScovery.Web.Helpers;

/// <summary>Adds baseline browser security headers and Content Security Policy to every HTTP response.</summary>
public sealed class SecurityHeadersMiddleware(
    RequestDelegate next,
    IHostEnvironment environment,
    IConfiguration configuration
)
{
    private const string BaseCspPolicy =
        "default-src 'self'; img-src 'self' data: blob:; style-src 'self'; script-src 'self'; "
        + "font-src 'self'; connect-src 'self'; manifest-src 'self'; form-action 'self'; "
        + "frame-src 'none'; worker-src 'none'; frame-ancestors 'none'; base-uri 'self'; object-src 'none'";

    private const string ProductionCspPolicy = BaseCspPolicy + "; upgrade-insecure-requests";

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.Remove("Server");
            headers.Remove("X-Powered-By");
            headers.TryAdd("X-Content-Type-Options", "nosniff");
            headers.TryAdd("X-Frame-Options", "DENY");
            headers.TryAdd("X-Permitted-Cross-Domain-Policies", "none");
            headers.TryAdd("Referrer-Policy", "strict-origin-when-cross-origin");
            var permissionsPolicy = context.Request.Path.StartsWithSegments(
                "/Attendance/Scan",
                StringComparison.OrdinalIgnoreCase
            )
                ? "camera=(self), microphone=(), geolocation=(), payment=(), usb=()"
                : "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
            headers.TryAdd("Permissions-Policy", permissionsPolicy);
            headers.TryAdd("Cross-Origin-Opener-Policy", "same-origin");
            headers.TryAdd("Cross-Origin-Resource-Policy", "same-origin");

            var enforceInDev = configuration.GetValue("Security:ForceCspEnforce", false);
            if (!environment.IsDevelopment() || enforceInDev)
            {
                var csp =
                    context.Request.IsHttps && !environment.IsDevelopment() && !environment.IsEnvironment("Testing")
                        ? ProductionCspPolicy
                        : BaseCspPolicy;
                headers.TryAdd("Content-Security-Policy", csp);
            }

            return Task.CompletedTask;
        });

        return next(context);
    }
}
