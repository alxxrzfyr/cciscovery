using CCIScovery.Web.Domain.Enums;
using CCIScovery.Web.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CCIScovery.Web.Features.Admin;

public sealed record AdminDashboardViewModel(
    int Organizations,
    int PendingOrganizations,
    int PendingEvents,
    int ApprovedEvents,
    int Users
);

[Authorize(Policy = AppPolicies.RequireAdministrator)]
public sealed class AdminController(AppDbContext db) : Controller
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var model = new AdminDashboardViewModel(
            await db.Organizations.CountAsync(cancellationToken),
            await db.Organizations.CountAsync(o => o.Status == OrganizationStatus.Pending, cancellationToken),
            await db.Events.CountAsync(e => e.Status == EventStatus.PendingApproval, cancellationToken),
            await db.Events.CountAsync(e => e.Status == EventStatus.Approved, cancellationToken),
            await db.Users.CountAsync(cancellationToken)
        );
        return View(model);
    }
}
