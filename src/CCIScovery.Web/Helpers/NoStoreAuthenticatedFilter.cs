using Microsoft.AspNetCore.Mvc.Filters;

namespace CCIScovery.Web.Helpers;

/// <summary>
/// Enforces no-cache, no-store headers on all dynamic MVC responses for authenticated users
/// while leaving static asset caching completely untouched.
/// </summary>
public sealed class NoStoreAuthenticatedFilter : IAlwaysRunResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (
            !context.HttpContext.Response.HasStarted
            && context.HttpContext.User.Identity?.IsAuthenticated == true
            && !context.ActionDescriptor.EndpointMetadata.OfType<AllowPrivateRevalidationAttribute>().Any()
        )
        {
            var headers = context.HttpContext.Response.Headers;
            // Match ASP.NET Core DefaultAntiforgery's exact values so rendering a form with
            // an antiforgery token (such as the layout logout form) does not trigger a
            // Cache-Control override warning on every authenticated page request.
            headers.CacheControl = "no-cache, no-store";
            headers.Pragma = "no-cache";
        }
    }

    public void OnResultExecuted(ResultExecutedContext context) { }
}

/// <summary>
/// Marks an action whose response is private, carries an ETag, and may be revalidated by the browser (for example a
/// profile image) instead of being forced to no-store. The action still sets its own Cache-Control.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class AllowPrivateRevalidationAttribute : Attribute;
