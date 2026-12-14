using System.Globalization;
using System.Text;
using System.Xml.Linq;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.EntityFrameworkCore;

namespace CCIScovery.Web.Controllers;

[AllowAnonymous]
public sealed class InfoController(AppDbContext db, TimeProvider clock) : Controller
{
    [HttpGet("/Info/Privacy")]
    [OutputCache(PolicyName = "PublicAnonymous")]
    public IActionResult Privacy() => View();

    [HttpGet("/Info/Terms")]
    [OutputCache(PolicyName = "PublicAnonymous")]
    public IActionResult Terms() => View();

    [HttpGet("/Info/Faq")]
    [OutputCache(PolicyName = "PublicAnonymous")]
    public IActionResult Faq() => View();

    [HttpGet("/Info/Accessibility")]
    [OutputCache(PolicyName = "PublicAnonymous")]
    public IActionResult Accessibility() => View();

    [HttpGet("/sitemap.xml")]
    [OutputCache(PolicyName = "PublicAnonymous")]
    public async Task<IActionResult> Sitemap(CancellationToken cancellationToken)
    {
        var baseUrl = $"{Request.Scheme}://{Request.Host}";
        var nowUtc = clock.GetUtcNow().UtcDateTime;

        var upcomingEvents = await db
            .Events.AsNoTracking()
            .Where(e =>
                e.Status == EventStatus.Approved
                && e.EndDateUtc >= nowUtc
                && e.Organization.Status != OrganizationStatus.Suspended
            )
            .OrderBy(e => e.StartDateUtc)
            .ThenBy(e => e.EventId)
            .Select(e => new { e.EventId, LastModified = e.UpdatedAtUtc ?? e.CreatedAtUtc })
            .Take(500)
            .ToListAsync(cancellationToken);

        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var urlset = new XElement(
            ns + "urlset",
            UrlElement(ns, $"{baseUrl}/"),
            UrlElement(ns, $"{baseUrl}/Events"),
            UrlElement(ns, $"{baseUrl}/Info/Faq"),
            UrlElement(ns, $"{baseUrl}/Info/Accessibility"),
            UrlElement(ns, $"{baseUrl}/Info/Privacy"),
            UrlElement(ns, $"{baseUrl}/Info/Terms"),
            upcomingEvents.Select(e => new XElement(
                ns + "url",
                new XElement(ns + "loc", $"{baseUrl}/Events/Details/{e.EventId}"),
                new XElement(ns + "lastmod", e.LastModified.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
            ))
        );

        var xml = $"<?xml version=\"1.0\" encoding=\"utf-8\"?>{urlset.ToString(SaveOptions.DisableFormatting)}";
        return Content(xml, "application/xml", Encoding.UTF8);
    }

    private static XElement UrlElement(XNamespace ns, string loc) => new(ns + "url", new XElement(ns + "loc", loc));
}
