using System.Diagnostics;
using CCIScovery.Web.Models.ViewModels;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CCIScovery.Web.Controllers;

[DisableRateLimiting]
public sealed class ErrorController : Controller
{
    [Route("Error")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Index()
    {
        if (
            HttpContext.Features.Get<IExceptionHandlerFeature>() is null
            && HttpContext.Features.Get<IStatusCodeReExecuteFeature>() is null
        )
        {
            Response.StatusCode = StatusCodes.Status500InternalServerError;
        }

        return View("Error", Build(StatusCodes.Status500InternalServerError));
    }

    [Route("Error/{statusCode:int}")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Status(int statusCode)
    {
        var clampedStatusCode = statusCode is >= 400 and <= 599 ? statusCode : StatusCodes.Status404NotFound;
        if (
            HttpContext.Features.Get<IStatusCodeReExecuteFeature>() is null
            && HttpContext.Features.Get<IExceptionHandlerFeature>() is null
        )
        {
            Response.StatusCode = clampedStatusCode;
        }

        var model = Build(clampedStatusCode);
        return clampedStatusCode == StatusCodes.Status429TooManyRequests
            ? View("RateLimited", model)
            : View("Error", model);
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
