using System.Globalization;
using CCIScovery.Web.Data;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using CCIScovery.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace CCIScovery.Web.Controllers;

[Authorize(Policy = AppPolicies.RequireAdministrator)]
public sealed partial class AdminController(
    AppDbContext db,
    TimeProvider clock,
    UserManager<ApplicationUser> users,
    RoleRevocationTracker revocationTracker,
    LiveUpdateTracker liveUpdates,
    IMemoryCache cache,
    IOutputCacheStore outputCache,
    ILogger<AdminController> logger
) : Controller
{
    public const int PageSize = 25;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var orgCounts = await db
            .Organizations.AsNoTracking()
            .GroupBy(o => o.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var eventCounts = await db
            .Events.AsNoTracking()
            .Where(e => e.Status == EventStatus.PendingApproval || e.Status == EventStatus.Approved)
            .GroupBy(e => e.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var userCount = await db.Users.CountAsync(cancellationToken);

        var model = new AdminDashboardViewModel(
            orgCounts.Sum(x => x.Count),
            orgCounts.Where(x => x.Status == OrganizationStatus.Pending).Sum(x => x.Count),
            eventCounts.Where(x => x.Status == EventStatus.PendingApproval).Sum(x => x.Count),
            eventCounts.Where(x => x.Status == EventStatus.Approved).Sum(x => x.Count),
            userCount
        );
        return View(model);
    }

    [HttpGet("/Admin/Events/Pending")]
    public async Task<IActionResult> PendingEvents(int page = 1, CancellationToken cancellationToken = default)
    {
        var query = db.Events.AsNoTracking().Where(e => e.Status == EventStatus.PendingApproval);
        var count = await query.CountAsync(cancellationToken);
        var totalPages = Math.Max(1, (int)Math.Ceiling(count / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);

        var events =
            count == 0
                ? []
                : await query
                    .OrderBy(e => e.StartDateUtc)
                    .ThenBy(e => e.EventId)
                    .Skip((page - 1) * PageSize)
                    .Take(PageSize)
                    .Select(e => new PendingEventModerationItemViewModel(
                        e.EventId,
                        e.Title,
                        e.Organization.Name,
                        e.Organization.ShortCode,
                        e.Category,
                        e.StartDateUtc,
                        e.EndDateUtc,
                        e.Capacity,
                        e.Venue,
                        e.Description,
                        e.EventType,
                        e.RegistrationDeadlineUtc,
                        e.VenueMapUrl
                    ))
                    .ToListAsync(cancellationToken);

        return View(
            new AdminPendingEventsViewModel
            {
                Events = events,
                Page = page,
                TotalPages = totalPages,
            }
        );
    }

    [HttpGet("/Admin/Events/Approved")]
    public async Task<IActionResult> ApprovedEvents(
        string? scope = ApprovedEventScopes.All,
        int page = 1,
        CancellationToken cancellationToken = default
    )
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var normalizedScope = ApprovedEventScopes.Normalize(scope);

        // Strict rule: only events that an administrator approved ever appear here. Draft, pending, returned
        // (rejected), cancelled and completed events are excluded for every scope, past or future.
        var approved = db.Events.AsNoTracking().Where(e => e.Status == EventStatus.Approved);

        var scopeCounts = await approved
            .GroupBy(e => e.EndDateUtc >= nowUtc)
            .Select(g => new { IsUpcoming = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var upcomingCount = scopeCounts.Where(x => x.IsUpcoming).Sum(x => x.Count);
        var pastCount = scopeCounts.Where(x => !x.IsUpcoming).Sum(x => x.Count);
        var allCount = upcomingCount + pastCount;

        var scopedCount = normalizedScope switch
        {
            ApprovedEventScopes.Upcoming => upcomingCount,
            ApprovedEventScopes.Past => pastCount,
            _ => allCount,
        };
        var totalPages = Math.Max(1, (int)Math.Ceiling(scopedCount / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);

        List<ApprovedEventItemViewModel> events;
        if (scopedCount == 0)
        {
            events = [];
        }
        else
        {
            var ordered = normalizedScope switch
            {
                ApprovedEventScopes.Upcoming => approved
                    .Where(e => e.EndDateUtc >= nowUtc)
                    .OrderBy(e => e.StartDateUtc)
                    .ThenBy(e => e.EventId),
                ApprovedEventScopes.Past => approved
                    .Where(e => e.EndDateUtc < nowUtc)
                    .OrderByDescending(e => e.EndDateUtc)
                    .ThenByDescending(e => e.StartDateUtc)
                    .ThenBy(e => e.EventId),
                _ => approved
                    .OrderBy(e => e.EndDateUtc >= nowUtc ? 0 : 1)
                    .ThenBy(e => e.EndDateUtc >= nowUtc ? e.StartDateUtc : (DateTime?)null)
                    .ThenByDescending(e => e.EndDateUtc < nowUtc ? e.EndDateUtc : (DateTime?)null)
                    .ThenBy(e => e.EventId),
            };

            events = await ordered
                .Skip((page - 1) * PageSize)
                .Take(PageSize)
                .Select(e => new ApprovedEventItemViewModel(
                    e.EventId,
                    e.Title,
                    e.Organization.Name,
                    e.Organization.ShortCode,
                    e.Category,
                    e.StartDateUtc,
                    e.EndDateUtc,
                    e.Venue,
                    e.Capacity,
                    e.Registrations.Count(r => r.Status == RegistrationStatus.Confirmed),
                    e.EndDateUtc < nowUtc
                ))
                .ToListAsync(cancellationToken);
        }

        return View(
            new AdminApprovedEventsViewModel
            {
                Events = events,
                Scope = normalizedScope,
                AllCount = allCount,
                UpcomingCount = upcomingCount,
                PastCount = pastCount,
                Page = page,
                TotalPages = totalPages,
            }
        );
    }

    [HttpGet("/Admin/Events/Details/{id:int}")]
    public async Task<IActionResult> EventDetails(
        int id,
        string? returnScope = null,
        CancellationToken cancellationToken = default
    )
    {
        string? normalizedReturnScope = null;
        if (!string.IsNullOrWhiteSpace(returnScope))
        {
            normalizedReturnScope = string.Equals(returnScope.Trim(), "pending", StringComparison.OrdinalIgnoreCase)
                ? "pending"
                : ApprovedEventScopes.Normalize(returnScope);
        }

        var model = await db
            .Events.AsNoTracking()
            .Where(e => e.EventId == id)
            .Select(e => new AdminEventDetailsViewModel
            {
                EventId = e.EventId,
                Title = e.Title,
                Description = e.Description,
                OrganizationName = e.Organization.Name,
                OrganizationShortCode = e.Organization.ShortCode,
                OrganizationStatus = e.Organization.Status,
                Category = e.Category,
                EventType = e.EventType,
                Status = e.Status,
                StartDateUtc = e.StartDateUtc,
                EndDateUtc = e.EndDateUtc,
                RegistrationDeadlineUtc = e.RegistrationDeadlineUtc,
                Venue = e.Venue,
                VenueMapUrl = e.VenueMapUrl,
                PosterPath = e.PosterPath,
                Capacity = e.Capacity,
                ConfirmedRegistrations = e.Registrations.Count(r => r.Status == RegistrationStatus.Confirmed),
                PresentRegistrations = e.Registrations.Count(r =>
                    r.Status == RegistrationStatus.Confirmed && r.AttendanceStatus == AttendanceStatus.Present
                ),
                CreatedAtUtc = e.CreatedAtUtc,
                UpdatedAtUtc = e.UpdatedAtUtc,
                ReturnReason = e.ReturnReason,
                ReturnScope = normalizedReturnScope,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (model is null)
        {
            return NotFound();
        }

        return View(model);
    }

    [HttpPost("/Admin/Events/Approve/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id, int? page = null, CancellationToken cancellationToken = default)
    {
        var evt = await db
            .Events.AsNoTracking()
            .Where(e => e.EventId == id)
            .Select(e => new
            {
                e.Status,
                OrganizationStatus = e.Organization.Status,
                e.EndDateUtc,
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (evt is null)
        {
            return NotFound();
        }

        if (evt.Status != EventStatus.PendingApproval)
        {
            TempData["ErrorMessage"] = "Only events awaiting approval can be approved.";
            return RedirectToPage(nameof(PendingEvents), page);
        }

        if (evt.OrganizationStatus != OrganizationStatus.Verified)
        {
            TempData["ErrorMessage"] = "Only events from verified organizations can be approved.";
            return RedirectToPage(nameof(PendingEvents), page);
        }

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (evt.EndDateUtc <= nowUtc)
        {
            TempData["ErrorMessage"] = "This event has already ended and cannot be approved.";
            return RedirectToPage(nameof(PendingEvents), page);
        }

        var updated = await db
            .Events.Where(e =>
                e.EventId == id
                && e.Status == EventStatus.PendingApproval
                && e.Organization.Status == OrganizationStatus.Verified
                && e.EndDateUtc > nowUtc
            )
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(e => e.Status, EventStatus.Approved)
                        .SetProperty(e => e.ReturnReason, (string?)null)
                        .SetProperty(e => e.UpdatedAtUtc, nowUtc),
                cancellationToken
            );

        if (updated == 0)
        {
            TempData["ErrorMessage"] = "Only events awaiting approval can be approved.";
            return RedirectToPage(nameof(PendingEvents), page);
        }

        await outputCache.EvictByTagAsync(CacheKeys.PublicEventsTag, cancellationToken);
        liveUpdates.NotifyAllWorkspacesChanged();

        _ = int.TryParse(
            users.GetUserId(User),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var adminUserId
        );
        LogEventApproved(logger, adminUserId, id);
        TempData["SuccessMessage"] = "Event approved.";
        return RedirectToPage(nameof(PendingEvents), page);
    }

    [HttpPost("/Admin/Events/Return/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Return(
        int id,
        string? reason,
        int? page = null,
        CancellationToken cancellationToken = default
    )
    {
        var evt = await db
            .Events.AsNoTracking()
            .Where(e => e.EventId == id)
            .Select(e => new { e.Status })
            .SingleOrDefaultAsync(cancellationToken);
        if (evt is null)
        {
            return NotFound();
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            TempData["ErrorMessage"] = "A return reason is required.";
            return RedirectToPage(nameof(PendingEvents), page);
        }

        var trimmedReason = reason.Trim();
        if (trimmedReason.Length > 1000)
        {
            TempData["ErrorMessage"] = "Return reason is too long.";
            return RedirectToPage(nameof(PendingEvents), page);
        }

        if (evt.Status != EventStatus.PendingApproval)
        {
            TempData["ErrorMessage"] = "Only events awaiting approval can be returned.";
            return RedirectToPage(nameof(PendingEvents), page);
        }

        var updatedAtUtc = clock.GetUtcNow().UtcDateTime;
        var updated = await db
            .Events.Where(e => e.EventId == id && e.Status == EventStatus.PendingApproval)
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(e => e.Status, EventStatus.Rejected)
                        .SetProperty(e => e.ReturnReason, trimmedReason)
                        .SetProperty(e => e.UpdatedAtUtc, updatedAtUtc),
                cancellationToken
            );

        if (updated == 0)
        {
            TempData["ErrorMessage"] = "Only events awaiting approval can be returned.";
            return RedirectToPage(nameof(PendingEvents), page);
        }

        _ = int.TryParse(
            users.GetUserId(User),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var adminUserId
        );
        var sanitizedReason = new string(
            trimmedReason.Select(c => c == '\r' || c == '\n' || char.IsControl(c) ? ' ' : c).ToArray()
        );
        liveUpdates.NotifyOrganizationsChanged();
        liveUpdates.NotifyAdminChanged();
        LogEventReturned(logger, adminUserId, id, sanitizedReason);
        TempData["InfoMessage"] = "Event returned to the organization.";
        return RedirectToPage(nameof(PendingEvents), page);
    }

    [HttpGet("/Admin/Organizations")]
    public async Task<IActionResult> Organizations(int page = 1, CancellationToken cancellationToken = default)
    {
        var query = db.Organizations.AsNoTracking();
        var count = await query.CountAsync(cancellationToken);
        var totalPages = Math.Max(1, (int)Math.Ceiling(count / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);

        var organizations = await query
            .OrderBy(o =>
                o.Status == OrganizationStatus.Pending ? 0
                : o.Status == OrganizationStatus.Verified ? 1
                : 2
            )
            .ThenBy(o => o.Name)
            .ThenBy(o => o.OrganizationId)
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .Select(o => new AdminOrganizationItemViewModel(
                o.OrganizationId,
                o.Name,
                o.ShortCode,
                o.ContactEmail,
                o.Status,
                o.Events.Count,
                o.CreatedAtUtc,
                o.Description
            ))
            .ToListAsync(cancellationToken);

        return View(
            new AdminOrganizationsViewModel
            {
                Organizations = organizations,
                Page = page,
                TotalPages = totalPages,
            }
        );
    }

    [HttpPost("/Admin/Organizations/Verify/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Verify(int id, int? page = null, CancellationToken cancellationToken = default)
    {
        var organization = await db
            .Organizations.AsNoTracking()
            .SingleOrDefaultAsync(o => o.OrganizationId == id, cancellationToken);
        if (organization is null)
        {
            return NotFound();
        }

        if (organization.Status != OrganizationStatus.Pending)
        {
            TempData["ErrorMessage"] = "Only pending organizations can be verified.";
            return RedirectToPage(nameof(Organizations), page);
        }

        var updated = await db
            .Organizations.Where(o => o.OrganizationId == id && o.Status == OrganizationStatus.Pending)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(o => o.Status, OrganizationStatus.Verified),
                cancellationToken
            );

        if (updated == 0)
        {
            TempData["ErrorMessage"] = "Only pending organizations can be verified.";
            return RedirectToPage(nameof(Organizations), page);
        }

        cache.Remove(CacheKeys.VerifiedOrganizations);
        await outputCache.EvictByTagAsync(CacheKeys.PublicEventsTag, cancellationToken);
        liveUpdates.NotifyAllWorkspacesChanged();

        _ = int.TryParse(
            users.GetUserId(User),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var adminUserId
        );
        LogOrganizationVerified(logger, adminUserId, id);
        TempData["SuccessMessage"] = "Organization verified.";
        return RedirectToPage(nameof(Organizations), page);
    }

    [HttpPost("/Admin/Organizations/Reject/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id, int? page = null, CancellationToken cancellationToken = default)
    {
        var organization = await db
            .Organizations.AsNoTracking()
            .SingleOrDefaultAsync(o => o.OrganizationId == id, cancellationToken);
        if (organization is null)
        {
            return NotFound();
        }

        if (organization.Status != OrganizationStatus.Pending)
        {
            TempData["ErrorMessage"] = "Only pending organizations can be rejected.";
            return RedirectToPage(nameof(Organizations), page);
        }

        var updated = await db
            .Organizations.Where(o => o.OrganizationId == id && o.Status == OrganizationStatus.Pending)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(o => o.Status, OrganizationStatus.Suspended),
                cancellationToken
            );

        if (updated == 0)
        {
            TempData["ErrorMessage"] = "Only pending organizations can be rejected.";
            return RedirectToPage(nameof(Organizations), page);
        }

        cache.Remove(CacheKeys.VerifiedOrganizations);
        await outputCache.EvictByTagAsync(CacheKeys.PublicEventsTag, cancellationToken);
        liveUpdates.NotifyAllWorkspacesChanged();

        _ = int.TryParse(
            users.GetUserId(User),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var adminUserId
        );
        LogOrganizationRejected(logger, adminUserId, id);
        TempData["InfoMessage"] = "Organization rejected.";
        return RedirectToPage(nameof(Organizations), page);
    }

    [HttpPost("/Admin/Organizations/Restore/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Restore(int id, int? page = null, CancellationToken cancellationToken = default)
    {
        var organization = await db
            .Organizations.AsNoTracking()
            .SingleOrDefaultAsync(o => o.OrganizationId == id, cancellationToken);
        if (organization is null)
        {
            return NotFound();
        }

        if (organization.Status != OrganizationStatus.Suspended)
        {
            TempData["ErrorMessage"] = "Only suspended organizations can be restored.";
            return RedirectToPage(nameof(Organizations), page);
        }

        var updated = await db
            .Organizations.Where(o => o.OrganizationId == id && o.Status == OrganizationStatus.Suspended)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(o => o.Status, OrganizationStatus.Verified),
                cancellationToken
            );

        if (updated == 0)
        {
            TempData["ErrorMessage"] = "Only suspended organizations can be restored.";
            return RedirectToPage(nameof(Organizations), page);
        }

        cache.Remove(CacheKeys.VerifiedOrganizations);
        await outputCache.EvictByTagAsync(CacheKeys.PublicEventsTag, cancellationToken);
        liveUpdates.NotifyAllWorkspacesChanged();

        _ = int.TryParse(
            users.GetUserId(User),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var adminUserId
        );
        LogOrganizationRestored(logger, adminUserId, id);
        TempData["SuccessMessage"] = "Organization restored and verified.";
        return RedirectToPage(nameof(Organizations), page);
    }

    [HttpGet("/Admin/Users")]
    public async Task<IActionResult> Users(int page = 1, CancellationToken cancellationToken = default)
    {
        var roleNames = AppRoles.All.ToArray();
        var userQuery = db.Users.AsNoTracking();
        var count = await userQuery.CountAsync(cancellationToken);
        var totalPages = Math.Max(1, (int)Math.Ceiling(count / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);

        var userItems = await userQuery
            .OrderBy(u => u.FullName)
            .ThenBy(u => u.Id)
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .Select(u => new AdminUserItemViewModel(
                u.Id,
                u.FullName,
                u.Email ?? string.Empty,
                db.UserRoles.Where(ur => ur.UserId == u.Id)
                    .Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name)
                    .Where(name => name != null && roleNames.Contains(name))
                    .OrderBy(name => name)
                    .Select(name => name!)
                    .FirstOrDefault()
                    ?? string.Empty,
                u.OrganizationId,
                u.Organization == null ? null : u.Organization.Name
            ))
            .ToListAsync(cancellationToken);

        var organizations = await db
            .Organizations.AsNoTracking()
            .OrderBy(o => o.Name)
            .ThenBy(o => o.OrganizationId)
            .Select(o => new OrganizationOption(o.OrganizationId, o.Name, o.ShortCode, o.Status))
            .ToListAsync(cancellationToken);

        return View(
            new AdminUsersViewModel
            {
                Users = userItems,
                Organizations = organizations,
                Page = page,
                TotalPages = totalPages,
            }
        );
    }

    [HttpPost("/Admin/Users/SetRole")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetRole(
        int userId,
        string? role,
        int? organizationId,
        int? page = null,
        CancellationToken cancellationToken = default
    )
    {
        if (
            !int.TryParse(
                users.GetUserId(User),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var currentUserId
            )
        )
        {
            return Challenge();
        }

        var selectedRole = role?.Trim() ?? string.Empty;
        if (!AppRoles.All.Contains(selectedRole))
        {
            TempData["ErrorMessage"] = "Select a valid role.";
            return RedirectToPage(nameof(Users), page);
        }

        var outcome = await db
            .Database.CreateExecutionStrategy()
            .ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear();

                var target = await users.FindByIdAsync(userId.ToString(CultureInfo.InvariantCulture));
                if (target is null)
                {
                    return SetRoleOutcome.NotFound();
                }

                if (target.Id == currentUserId && selectedRole != AppRoles.Administrator)
                {
                    return SetRoleOutcome.Error("You cannot remove your own Administrator role.");
                }

                int? resolvedOrganizationId = null;
                if (selectedRole == AppRoles.Organization)
                {
                    if (organizationId is null)
                    {
                        return SetRoleOutcome.Error("Select an organization for the Organization role.");
                    }

                    var organizationExists = await db
                        .Organizations.AsNoTracking()
                        .AnyAsync(o => o.OrganizationId == organizationId.Value, cancellationToken);
                    if (!organizationExists)
                    {
                        return SetRoleOutcome.Error("Select a valid organization.");
                    }

                    resolvedOrganizationId = organizationId.Value;
                }

                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

                var currentRoles = await users.GetRolesAsync(target);
                if (
                    currentRoles.Count == 1
                    && string.Equals(currentRoles[0], selectedRole, StringComparison.Ordinal)
                    && target.OrganizationId == resolvedOrganizationId
                )
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return SetRoleOutcome.Unchanged();
                }

                if (
                    currentRoles.Contains(AppRoles.Administrator, StringComparer.Ordinal)
                    && selectedRole != AppRoles.Administrator
                )
                {
                    var hasOtherAdmin = await db
                        .UserRoles.AsNoTracking()
                        .Where(ur => ur.UserId != target.Id)
                        .Join(db.Roles.AsNoTracking(), ur => ur.RoleId, r => r.Id, (ur, r) => r.Name)
                        .AnyAsync(name => name == AppRoles.Administrator, cancellationToken);
                    if (!hasOtherAdmin)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        return SetRoleOutcome.Error("At least one administrator account must remain.");
                    }
                }

                var previousRoleSummary = string.Join(",", currentRoles);

                if (currentRoles.Count > 0)
                {
                    var removeResult = await users.RemoveFromRolesAsync(target, currentRoles);
                    if (!removeResult.Succeeded)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        return SetRoleOutcome.Error("Could not update the user role.");
                    }
                }

                var addResult = await users.AddToRoleAsync(target, selectedRole);
                if (!addResult.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return SetRoleOutcome.Error("Could not update the user role.");
                }

                target.OrganizationId = resolvedOrganizationId;
                var updateResult = await users.UpdateAsync(target);
                if (!updateResult.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return SetRoleOutcome.Error("Could not update the user role.");
                }

                var stampResult = await users.UpdateSecurityStampAsync(target);
                if (!stampResult.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return SetRoleOutcome.Error("Could not update the user role.");
                }

                var validStamp = await users.GetSecurityStampAsync(target);
                await transaction.CommitAsync(cancellationToken);
                return SetRoleOutcome.Updated(target.Id, previousRoleSummary, resolvedOrganizationId, validStamp);
            });

        switch (outcome.Kind)
        {
            case SetRoleOutcomeKind.NotFound:
                return NotFound();
            case SetRoleOutcomeKind.Error:
                TempData["ErrorMessage"] = outcome.ErrorMessage;
                return RedirectToPage(nameof(Users), page);
            case SetRoleOutcomeKind.Unchanged:
                TempData["InfoMessage"] = "No role changes were needed.";
                return RedirectToPage(nameof(Users), page);
            case SetRoleOutcomeKind.Updated:
                revocationTracker.MarkRevoked(outcome.TargetUserId, outcome.ValidSecurityStamp);
                liveUpdates.NotifyAdminChanged();
                liveUpdates.NotifyOrganizationsChanged();
                liveUpdates.NotifyUserChanged(outcome.TargetUserId);
                LogUserRoleUpdated(
                    logger,
                    currentUserId,
                    outcome.TargetUserId,
                    outcome.PreviousRoles,
                    selectedRole,
                    outcome.OrganizationId
                );
                TempData["SuccessMessage"] = "User role updated.";
                return RedirectToPage(nameof(Users), page);
            default:
                TempData["ErrorMessage"] = "Could not update the user role.";
                return RedirectToPage(nameof(Users), page);
        }
    }

    private RedirectToActionResult RedirectToPage(string actionName, int? page) =>
        page is > 1 ? RedirectToAction(actionName, new { page = page.Value }) : RedirectToAction(actionName);

    private enum SetRoleOutcomeKind
    {
        NotFound,
        Error,
        Unchanged,
        Updated,
    }

    private sealed record SetRoleOutcome(
        SetRoleOutcomeKind Kind,
        string? ErrorMessage = null,
        int TargetUserId = 0,
        string PreviousRoles = "",
        int? OrganizationId = null,
        string? ValidSecurityStamp = null
    )
    {
        public static SetRoleOutcome NotFound() => new(SetRoleOutcomeKind.NotFound);

        public static SetRoleOutcome Error(string message) => new(SetRoleOutcomeKind.Error, ErrorMessage: message);

        public static SetRoleOutcome Unchanged() => new(SetRoleOutcomeKind.Unchanged);

        public static SetRoleOutcome Updated(
            int targetUserId,
            string previousRoles,
            int? organizationId,
            string? validSecurityStamp
        ) =>
            new(
                SetRoleOutcomeKind.Updated,
                TargetUserId: targetUserId,
                PreviousRoles: previousRoles,
                OrganizationId: organizationId,
                ValidSecurityStamp: validSecurityStamp
            );
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Event {ModeratedEventId} approved by administrator {AdminUserId}"
    )]
    private static partial void LogEventApproved(ILogger logger, int adminUserId, int moderatedEventId);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Event {ModeratedEventId} returned by administrator {AdminUserId} with reason: {Reason}"
    )]
    private static partial void LogEventReturned(ILogger logger, int adminUserId, int moderatedEventId, string reason);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Organization {OrganizationId} verified by administrator {AdminUserId}"
    )]
    private static partial void LogOrganizationVerified(ILogger logger, int adminUserId, int organizationId);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Organization {OrganizationId} rejected by administrator {AdminUserId}"
    )]
    private static partial void LogOrganizationRejected(ILogger logger, int adminUserId, int organizationId);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Organization {OrganizationId} restored and verified by administrator {AdminUserId}"
    )]
    private static partial void LogOrganizationRestored(ILogger logger, int adminUserId, int organizationId);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "User {TargetUserId} role updated by administrator {AdminUserId} from [{PreviousRoles}] to {NewRole} (org {OrganizationId})"
    )]
    private static partial void LogUserRoleUpdated(
        ILogger logger,
        int adminUserId,
        int targetUserId,
        string previousRoles,
        string newRole,
        int? organizationId
    );
}
