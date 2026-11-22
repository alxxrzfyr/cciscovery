using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace CCIScovery.Web.Features.Shared;

public sealed class ErrorViewModel
{
    public string? RequestId { get; init; }
    public int StatusCode { get; init; } = 500;
    public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
}

public sealed class ErrorController : Controller
{
    [Route("Error")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Index() => View("Error", Build(500));

    [Route("Error/{statusCode:int}")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Status(int statusCode) => View("Error", Build(statusCode));

    private ErrorViewModel Build(int statusCode) =>
        new() { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier, StatusCode = statusCode };
}
