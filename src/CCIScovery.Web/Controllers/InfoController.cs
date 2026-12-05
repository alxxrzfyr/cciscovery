using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CCIScovery.Web.Controllers;

[AllowAnonymous]
public sealed class InfoController : Controller
{
    [HttpGet("/Info/Privacy")]
    public IActionResult Privacy() => View();

    [HttpGet("/Info/Terms")]
    public IActionResult Terms() => View();

    [HttpGet("/Info/Faq")]
    public IActionResult Faq() => View();

    [HttpGet("/Info/Accessibility")]
    public IActionResult Accessibility() => View();
}
