using Microsoft.AspNetCore.Mvc.Filters;

namespace CCIScovery.Web.Helpers;

/// <summary>
/// Enforces private, no-store caching on all dynamic MVC responses for authenticated users
/// while leaving static asset caching completely untouched.
/// </summary>
public sealed class NoStoreAuthenticatedFilter : IAlwaysRunResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.HttpContext.User.Identity?.IsAuthenticated == true)
        {
            var headers = context.HttpContext.Response.Headers;
            headers.CacheControl = "private, no-store, max-age=0";
            headers.Pragma = "no-cache";
        }
    }

    public void OnResultExecuted(ResultExecutedContext context) { }
}
