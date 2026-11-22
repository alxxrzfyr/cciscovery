using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CCIScovery.Web.Features.Events;

[AllowAnonymous]
public sealed class EventsController(ListEventsQuery listEvents, EventDetailsQuery eventDetails) : Controller
{
    public async Task<IActionResult> Index(
        [FromQuery] EventSearchCriteria criteria,
        CancellationToken cancellationToken
    ) => View(await listEvents.ExecuteAsync(criteria, cancellationToken));

    [HttpGet("Events/Details/{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        var model = await eventDetails.ExecuteAsync(id, cancellationToken);
        return model is null ? NotFound() : View(model);
    }
}
