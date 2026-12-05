using System.Diagnostics;
using CCIScovery.Web.Models.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CCIScovery.Web.Controllers;

[DisableRateLimiting]
public sealed class ErrorController : Controller
{
    [Route("Error")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Index() => View("Error", Build(500));

    [Route("Error/{statusCode:int}")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Status(int statusCode)
    {
        var model = Build(statusCode);
        return statusCode == StatusCodes.Status429TooManyRequests ? View("RateLimited", model) : View("Error", model);
    }

    private ErrorViewModel Build(int statusCode) =>
        new()
        {
            RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
            StatusCode = statusCode,
            RetryAfterSeconds =
                HttpContext.Items.TryGetValue("RateLimitRetryAfterSeconds", out var value) && value is int seconds
                    ? seconds
                    : null,
        };
}
