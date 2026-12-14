using System.Globalization;
using System.Security.Claims;
using CCIScovery.Web.Data;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models.Enums;
using CCIScovery.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CCIScovery.Web.Controllers;

[Authorize(Policy = AppPolicies.RequireStudent)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ProfileController(AppDbContext db, ProfileImages images) : Controller
{
    private int StudentId =>
        int.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var id
        )
            ? id
            : 0;

    [HttpGet("/Profile")]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var id = StudentId;
        var profile = await db
            .Users.AsNoTracking()
            .Where(user => user.Id == id)
            .Select(user => new StudentProfileInputModel
            {
                StudentId = user.Id,
                Email = user.Email,
                FullName = user.FullName,
                StudentNumber = user.StudentNumber,
                ProgramCode = user.ProgramCode,
            })
            .SingleOrDefaultAsync(cancellationToken);
        return profile is null ? Challenge() : View(profile);
    }

    [HttpPost("/Profile")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(StudentProfileInputModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var id = StudentId;
        var student = await db.Users.SingleOrDefaultAsync(user => user.Id == id, cancellationToken);
        if (student is null)
        {
            return Challenge();
        }
        input.Email = student.Email;
        input.StudentId = id;
        if (!ModelState.IsValid)
        {
            return View(input);
        }

        student.FullName = input.FullName.Trim();
        student.StudentNumber = input.StudentNumber?.Trim();
        student.ProgramCode = input.ProgramCode?.Trim();
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            ModelState.AddModelError(string.Empty, "Your account changed. Reload your profile and try again.");
            return View(input);
        }
        TempData["SuccessMessage"] = "Student profile updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("/Profile/Photo")]
    public IActionResult Photo() => StudentId > 0 ? images.Student(StudentId).Read() : Challenge();

    [HttpPost("/Profile/Photo")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(PosterStorage.MaxRequestBytes)]
    public async Task<IActionResult> Photo(IFormFile? image, bool remove, CancellationToken cancellationToken)
    {
        var id = StudentId;
        if (id <= 0 || !await db.Users.AsNoTracking().AnyAsync(user => user.Id == id, cancellationToken))
        {
            return Challenge();
        }
        var error = await images.Student(id).UpdateAsync(image, remove, cancellationToken);
        TempData[error is null ? "SuccessMessage" : "ErrorMessage"] = error
            ?? (remove ? "Photo removed." : "Photo updated.");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("/Profile/Logos/{id:int}")]
    public async Task<IActionResult> Logo(int id, CancellationToken cancellationToken)
    {
        if (
            !await db
                .Organizations.AsNoTracking()
                .AnyAsync(o => o.OrganizationId == id && o.Status == OrganizationStatus.Verified, cancellationToken)
        )
        {
            return NotFound();
        }
        return images.Organization(id).Read();
    }
}
