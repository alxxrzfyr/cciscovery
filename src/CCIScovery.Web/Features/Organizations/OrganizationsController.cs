using System.Globalization;
using CCIScovery.Web.Domain.Entities;
using CCIScovery.Web.Domain.Enums;
using CCIScovery.Web.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CCIScovery.Web.Features.Organizations;

public sealed record OrganizerWorkspaceViewModel(string FullName, string? OrganizationName);

[Authorize(Policy = AppPolicies.RequireOrganizerOrAdmin)]
public sealed class OrganizationsController(AppDbContext db, UserManager<ApplicationUser> users) : Controller
{
    public async Task<IActionResult> Manage(CancellationToken cancellationToken)
    {
        var rawUserId = users.GetUserId(User);
        if (!int.TryParse(rawUserId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId))
        {
            return Challenge();
        }

        var me = await db
            .Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new OrganizerWorkspaceViewModel(
                u.FullName,
                u.Organization != null ? u.Organization.Name : null
            ))
            .SingleOrDefaultAsync(cancellationToken);

        // The account was deleted while its cookie was still valid.
        return me is null ? Challenge() : View(me);
    }
}
