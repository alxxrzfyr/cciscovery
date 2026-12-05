using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using CCIScovery.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CCIScovery.Web.Controllers;

public sealed partial class AuthController(
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    UnknownAccountLockoutTracker unknownLockout,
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
            return await RedirectAuthenticatedUserAsync(returnUrl);
        }

        return View(new LoginViewModel { ReturnUrl = returnUrl });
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
            ModelState.AddModelError(string.Empty, GenericLoginError);
            return View(model);
        }

        var result = await signIn.PasswordSignInAsync(user, model.Password, model.RememberMe, lockoutOnFailure: true);
        if (result.Succeeded)
        {
            LogUserSignedIn(logger);
            var roles = await users.GetRolesAsync(user);
            return RedirectAfterLogin(model.ReturnUrl, roles);
        }

        // Identical generic message for wrong password, unknown email, and lockout to prevent account enumeration.
        ModelState.AddModelError(string.Empty, GenericLoginError);
        return View(model);
    }

    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> Register(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return await RedirectAuthenticatedUserAsync(returnUrl);
        }

        return View(new RegisterViewModel { ReturnUrl = returnUrl });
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
        LogStudentRegistered(logger);
        return RedirectAfterLogin(model.ReturnUrl, [AppRoles.Student]);
    }

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return RedirectToAction("Index", "Events");
    }

    [AllowAnonymous, HttpGet]
    public IActionResult AccessDenied()
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return View();
    }

    private async Task<IActionResult> RedirectAuthenticatedUserAsync(string? returnUrl)
    {
        if (Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        var current = await users.GetUserAsync(User);
        if (current is null)
        {
            return RedirectToAction("Index", "Events");
        }

        var roles = await users.GetRolesAsync(current);
        return RedirectAfterLogin(null, roles);
    }

    private IActionResult RedirectAfterLogin(string? returnUrl, IEnumerable<string> roles)
    {
        if (Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        var roleSet = roles as ICollection<string> ?? roles.ToList();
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

        return RedirectToAction("Index", "Events");
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "User signed in")]
    private static partial void LogUserSignedIn(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "New student account registered")]
    private static partial void LogStudentRegistered(ILogger logger);
}
