using System.Security.Claims;
using CCIScovery.Web.Data;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using CCIScovery.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace CCIScovery.Web.Controllers;

public sealed partial class AuthController(
    AppDbContext db,
    TimeProvider clock,
    ProfileImages images,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    UnknownAccountLockoutTracker unknownLockout,
    RoleRevocationTracker revocationTracker,
    LiveUpdateTracker liveUpdates,
    ILogger<AuthController> logger
) : Controller
{
    private const string GenericLoginError = "Invalid email or password.";
    private const string GenericRegisterDuplicateError =
        "We could not create an account with those details. If you already have an account, try logging in.";

    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            var redirect = await RedirectAuthenticatedUserAsync(returnUrl);
            if (redirect is not null)
            {
                return redirect;
            }
        }

        return View(new LoginViewModel { ReturnUrl = SanitizeReturnUrl(returnUrl) });
    }

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("auth-login")]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var normalizedEmail = model.Email.Trim();
        var user = await users.FindByEmailAsync(normalizedEmail);
        if (user is null)
        {
            unknownLockout.EqualizeAndRecordFailure(normalizedEmail, model.Password);
            LogLoginFailedUnknownAccount(logger);
            ModelState.AddModelError(string.Empty, GenericLoginError);
            return View(model);
        }

        var result = await signIn.PasswordSignInAsync(user, model.Password, model.RememberMe, lockoutOnFailure: true);
        if (result.Succeeded)
        {
            LogUserSignedIn(logger, user.Id);
            var roles = await users.GetRolesAsync(user);
            return RedirectAfterLogin(model.ReturnUrl, roles);
        }

        LogLoginFailed(logger, user.Id, result.IsLockedOut);
        // Identical generic message for wrong password, unknown email, and lockout to prevent account enumeration.
        ModelState.AddModelError(string.Empty, GenericLoginError);
        return View(model);
    }

    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> Register(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            var redirect = await RedirectAuthenticatedUserAsync(returnUrl);
            if (redirect is not null)
            {
                return redirect;
            }
        }

        return View(new RegisterViewModel { ReturnUrl = SanitizeReturnUrl(returnUrl) });
    }

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken, EnableRateLimiting("auth-register")]
    public async Task<IActionResult> Register(RegisterViewModel model, string? returnUrl = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        model.ReturnUrl ??= returnUrl;

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var email = model.Email.Trim();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = model.FullName.Trim(),
            StudentNumber = string.IsNullOrWhiteSpace(model.StudentNumber) ? null : model.StudentNumber.Trim(),
        };

        var created = await users.CreateAsync(user, model.Password);
        if (!created.Succeeded)
        {
            var hasDuplicate = created.Errors.Any(e =>
                string.Equals(e.Code, "DuplicateEmail", StringComparison.Ordinal)
                || string.Equals(e.Code, "DuplicateUserName", StringComparison.Ordinal)
            );
            if (hasDuplicate)
            {
                ModelState.AddModelError(string.Empty, GenericRegisterDuplicateError);
            }

            foreach (var error in created.Errors)
            {
                if (
                    string.Equals(error.Code, "DuplicateEmail", StringComparison.Ordinal)
                    || string.Equals(error.Code, "DuplicateUserName", StringComparison.Ordinal)
                )
                {
                    continue;
                }

                ModelState.AddModelError(string.Empty, error.Description);
            }

            return View(model);
        }

        // Public sign-up is always a student. Organization and Administrator roles are granted by an administrator.
        var roleResult = await users.AddToRoleAsync(user, AppRoles.Student);
        if (!roleResult.Succeeded)
        {
            await users.DeleteAsync(user);
            foreach (var error in roleResult.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }

            return View(model);
        }

        await signIn.SignInAsync(user, isPersistent: false);
        liveUpdates.NotifyAdminChanged();
        LogStudentRegistered(logger, user.Id);
        return RedirectAfterLogin(model.ReturnUrl, [AppRoles.Student]);
    }

    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> RegisterOrganization(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            var redirect = await RedirectAuthenticatedUserAsync(returnUrl);
            if (redirect is not null)
            {
                return redirect;
            }
        }

        return View(new RegisterOrganizationViewModel { ReturnUrl = SanitizeReturnUrl(returnUrl) });
    }

    [
        AllowAnonymous,
        HttpPost,
        ValidateAntiForgeryToken,
        EnableRateLimiting("auth-register"),
        RequestSizeLimit(PosterStorage.MaxRequestBytes),
        RequestFormLimits(MultipartBodyLengthLimit = PosterStorage.MaxRequestBytes)
    ]
    public async Task<IActionResult> RegisterOrganization(
        RegisterOrganizationViewModel model,
        string? returnUrl = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(model);
        model.ReturnUrl ??= returnUrl;

        if (model.LogoFile is not null)
        {
            var logoValidation = await PosterStorage.ValidateAsync(model.LogoFile, cancellationToken);
            if (!logoValidation.IsValid)
            {
                ModelState.AddModelError(nameof(model.LogoFile), "Choose a PNG, JPG, or WebP image up to 5 MB.");
            }
        }

        var orgName = (model.OrganizationName ?? string.Empty).Trim();
        if (!HasModelError(nameof(model.OrganizationName)) && orgName.Length < 3)
        {
            ModelState.AddModelError(
                nameof(model.OrganizationName),
                "Organization name must be at least 3 characters."
            );
        }

        var shortCode = (model.ShortCode ?? string.Empty).Trim().ToUpperInvariant();
        if (!HasModelError(nameof(model.ShortCode)) && shortCode.Length < 2)
        {
            ModelState.AddModelError(nameof(model.ShortCode), "Short code must be at least 2 characters.");
        }

        var bio = (model.Bio ?? string.Empty).Trim();
        if (!HasModelError(nameof(model.Bio)) && bio.Length < 10)
        {
            ModelState.AddModelError(nameof(model.Bio), "Bio must be at least 10 characters.");
        }

        if (
            !HasModelError(nameof(model.ShortCode))
            && shortCode.Length >= 2
            && await db.Organizations.AsNoTracking().AnyAsync(o => o.ShortCode == shortCode, cancellationToken)
        )
        {
            ModelState.AddModelError(nameof(model.ShortCode), "Short code is already in use.");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var email = model.Email.Trim();
        var registrationOutcome = await db
            .Database.CreateExecutionStrategy()
            .ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear();
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

                var organization = new Organization
                {
                    Name = orgName,
                    ShortCode = shortCode,
                    Description = bio,
                    ContactEmail = email,
                    Status = OrganizationStatus.Pending,
                    CreatedAtUtc = clock.GetUtcNow().UtcDateTime,
                };

                db.Organizations.Add(organization);
                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return OrganizationRegistrationOutcome.DuplicateShortCode();
                }

                var user = new ApplicationUser
                {
                    UserName = email,
                    Email = email,
                    FullName = orgName.Length > 120 ? orgName[..120] : orgName,
                    OrganizationId = organization.OrganizationId,
                };

                var created = await users.CreateAsync(user, model.Password);
                if (!created.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return OrganizationRegistrationOutcome.IdentityFailed(created.Errors, maskDuplicates: true);
                }

                var roleResult = await users.AddToRoleAsync(user, AppRoles.Organization);
                if (!roleResult.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return OrganizationRegistrationOutcome.IdentityFailed(roleResult.Errors, maskDuplicates: false);
                }

                await transaction.CommitAsync(cancellationToken);
                return OrganizationRegistrationOutcome.Succeeded(organization, user);
            });

        if (registrationOutcome.IsDuplicateShortCode)
        {
            ModelState.AddModelError(nameof(model.ShortCode), "Short code is already in use.");
            return View(model);
        }

        if (registrationOutcome.Errors is not null)
        {
            var hasDuplicate =
                registrationOutcome.MaskDuplicates
                && registrationOutcome.Errors.Any(e =>
                    string.Equals(e.Code, "DuplicateEmail", StringComparison.Ordinal)
                    || string.Equals(e.Code, "DuplicateUserName", StringComparison.Ordinal)
                );
            if (hasDuplicate)
            {
                ModelState.AddModelError(string.Empty, GenericRegisterDuplicateError);
            }

            foreach (var error in registrationOutcome.Errors)
            {
                if (
                    registrationOutcome.MaskDuplicates
                    && (
                        string.Equals(error.Code, "DuplicateEmail", StringComparison.Ordinal)
                        || string.Equals(error.Code, "DuplicateUserName", StringComparison.Ordinal)
                    )
                )
                {
                    continue;
                }

                ModelState.AddModelError(string.Empty, error.Description);
            }

            return View(model);
        }

        var createdOrg = registrationOutcome.Organization!;
        var createdUser = registrationOutcome.User!;

        string? logoError = null;
        if (model.LogoFile is { Length: > 0 })
        {
            logoError = await images
                .Organization(createdOrg.OrganizationId)
                .UpdateAsync(model.LogoFile, remove: false, cancellationToken);
        }

        await signIn.SignInAsync(createdUser, isPersistent: false);
        liveUpdates.NotifyAdminChanged();
        liveUpdates.NotifyOrganizationsChanged();
        LogOrganizationRegistered(logger, createdUser.Id, createdOrg.OrganizationId);

        TempData["InfoMessage"] = logoError is null
            ? "Organization account created. An administrator will review and verify your organization before you can submit events."
            : "Organization account created. An administrator will review and verify your organization before you can submit events. Your logo could not be saved right now—you can upload it from Organization profile.";
        return RedirectAfterLogin(model.ReturnUrl, [AppRoles.Organization]);
    }

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        var currentUser = await users.GetUserAsync(User);
        if (currentUser is not null)
        {
            await users.UpdateSecurityStampAsync(currentUser);
            var validStamp = await users.GetSecurityStampAsync(currentUser);
            revocationTracker.MarkRevoked(currentUser.Id, validStamp);
            liveUpdates.NotifyUserChanged(currentUser.Id);
            LogUserSignedOut(logger, currentUser.Id);
        }

        await signIn.SignOutAsync();
        return LocalRedirect("/");
    }

    [AllowAnonymous, HttpGet]
    public IActionResult AccessDenied()
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return View();
    }

    private async Task<IActionResult?> RedirectAuthenticatedUserAsync(string? returnUrl)
    {
        var current = await users.GetUserAsync(User);
        if (current is null)
        {
            await signIn.SignOutAsync();
            HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
            return null;
        }

        var roles = await users.GetRolesAsync(current);
        return RedirectAfterLogin(returnUrl, roles);
    }

    private IActionResult RedirectAfterLogin(string? returnUrl, IEnumerable<string> roles)
    {
        var roleSet = roles as ICollection<string> ?? roles.ToList();
        if (!string.IsNullOrWhiteSpace(returnUrl) && IsAllowedReturnUrlForRoles(returnUrl, roleSet))
        {
            return LocalRedirect(returnUrl);
        }

        if (roleSet.Contains(AppRoles.Administrator))
        {
            return RedirectToAction("Index", "Admin");
        }

        if (roleSet.Contains(AppRoles.Organization))
        {
            return RedirectToAction("Manage", "Organizations");
        }

        if (roleSet.Contains(AppRoles.Student))
        {
            return Redirect("/Events");
        }

        return LocalRedirect("/");
    }

    private bool HasModelError(string key) => ModelState.TryGetValue(key, out var entry) && entry.Errors.Count > 0;

    private string? SanitizeReturnUrl(string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(returnUrl) || !Url.IsLocalUrl(returnUrl))
        {
            return null;
        }

        return IsSelfReferentialAuthPath(ExtractPath(returnUrl)) ? null : returnUrl;
    }

    private bool IsAllowedReturnUrlForRoles(string returnUrl, ICollection<string> roleSet)
    {
        if (!Url.IsLocalUrl(returnUrl))
        {
            return false;
        }

        var path = ExtractPath(returnUrl);
        if (IsSelfReferentialAuthPath(path))
        {
            return false;
        }

        if (roleSet.Contains(AppRoles.Administrator))
        {
            return MatchesPathPrefix(path, "/Admin") || MatchesPathPrefix(path, "/Info");
        }

        if (roleSet.Contains(AppRoles.Organization))
        {
            return MatchesPathPrefix(path, "/Organizations/Manage")
                || MatchesPathPrefix(path, "/Organizations/Profile")
                || MatchesPathPrefix(path, "/Organizations/Events")
                || MatchesPathPrefix(path, "/Attendance/Scan")
                || MatchesPathPrefix(path, "/Info");
        }

        if (roleSet.Contains(AppRoles.Student))
        {
            return MatchesPathPrefix(path, "/Events")
                || MatchesPathPrefix(path, "/Registrations")
                || MatchesPathPrefix(path, "/Bookmarks")
                || MatchesPathPrefix(path, "/Schedule")
                || MatchesPathPrefix(path, "/Profile")
                || MatchesPathPrefix(path, "/Attendance/Ticket")
                || MatchesPathPrefix(path, "/Info")
                || MatchesPathPrefix(path, "/");
        }

        return false;
    }

    private static string ExtractPath(string localUrl)
    {
        var normalized = localUrl.StartsWith("~/", StringComparison.Ordinal) ? localUrl[1..] : localUrl;
        var separatorIndex = normalized.IndexOfAny(['?', '#']);
        return separatorIndex >= 0 ? normalized[..separatorIndex] : normalized;
    }

    private static bool IsSelfReferentialAuthPath(string path) =>
        MatchesPathPrefix(path, "/Auth/Login")
        || MatchesPathPrefix(path, "/Auth/Register")
        || MatchesPathPrefix(path, "/Auth/RegisterOrganization")
        || MatchesPathPrefix(path, "/Auth/Logout")
        || MatchesPathPrefix(path, "/Auth/AccessDenied");

    private static bool MatchesPathPrefix(string path, string prefix)
    {
        if (string.Equals(prefix, "/", StringComparison.Ordinal))
        {
            return string.Equals(path, "/", StringComparison.Ordinal);
        }

        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return path.Length == prefix.Length || path[prefix.Length] == '/';
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "User {UserId} signed in")]
    private static partial void LogUserSignedIn(ILogger logger, int userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "New student account {UserId} registered")]
    private static partial void LogStudentRegistered(ILogger logger, int userId);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Organization account {UserId} registered for pending organization {OrganizationId}"
    )]
    private static partial void LogOrganizationRegistered(ILogger logger, int userId, int organizationId);

    private sealed class OrganizationRegistrationOutcome
    {
        public Organization? Organization { get; init; }
        public ApplicationUser? User { get; init; }
        public bool IsDuplicateShortCode { get; init; }
        public IReadOnlyList<IdentityError>? Errors { get; init; }
        public bool MaskDuplicates { get; init; }

        public static OrganizationRegistrationOutcome Succeeded(Organization organization, ApplicationUser user) =>
            new() { Organization = organization, User = user };

        public static OrganizationRegistrationOutcome DuplicateShortCode() => new() { IsDuplicateShortCode = true };

        public static OrganizationRegistrationOutcome IdentityFailed(
            IEnumerable<IdentityError> errors,
            bool maskDuplicates
        ) => new() { Errors = [.. errors], MaskDuplicates = maskDuplicates };
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Login failed for unknown account")]
    private static partial void LogLoginFailedUnknownAccount(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Login failed for user {UserId} (LockedOut={IsLockedOut})")]
    private static partial void LogLoginFailed(ILogger logger, int userId, bool isLockedOut);

    [LoggerMessage(Level = LogLevel.Information, Message = "User {UserId} signed out")]
    private static partial void LogUserSignedOut(ILogger logger, int userId);
}
