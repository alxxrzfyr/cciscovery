using System.ComponentModel.DataAnnotations;
using CCIScovery.Web.Helpers;

namespace CCIScovery.Web.Models.ViewModels;

public sealed class LoginViewModel
{
    [Required, EmailAddress]
    public string Email
    {
        get;
        set => field = value?.Trim() ?? string.Empty;
    } = string.Empty;

    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [Display(Name = "Remember me")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}

public sealed class RegisterViewModel
{
    [Required, StringLength(120), Display(Name = "Full name")]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(256)]
    public string Email
    {
        get;
        set => field = value?.Trim() ?? string.Empty;
    } = string.Empty;

    [StringLength(32), Display(Name = "Student number (optional)")]
    public string? StudentNumber { get; set; }

    [Required, DataType(DataType.Password), StringLength(100, MinimumLength = 8)]
    public string Password { get; set; } = string.Empty;

    [
        Required,
        DataType(DataType.Password),
        Display(Name = "Confirm password"),
        Compare(nameof(Password), ErrorMessage = "The passwords do not match.")
    ]
    public string ConfirmPassword { get; set; } = string.Empty;

    [
        MustBeTrue(ErrorMessage = "You must agree to the Terms of Service and Privacy Notice."),
        Display(Name = "I agree to the Terms of Service and Privacy Notice")
    ]
    public bool AcceptTerms { get; set; }

    public string? ReturnUrl { get; set; }
}

public sealed class RegisterOrganizationViewModel
{
    [Required, StringLength(150, MinimumLength = 3), Display(Name = "Organization name")]
    public string OrganizationName { get; set; } = string.Empty;

    [Required, StringLength(24, MinimumLength = 2), Display(Name = "Short code")]
    public string ShortCode { get; set; } = string.Empty;

    [Required, StringLength(1000, MinimumLength = 10), Display(Name = "Bio")]
    public string Bio { get; set; } = string.Empty;

    [Display(Name = "Organization logo (optional)")]
    public IFormFile? LogoFile { get; set; }

    [Required, EmailAddress, StringLength(256)]
    public string Email
    {
        get;
        set => field = value?.Trim() ?? string.Empty;
    } = string.Empty;

    [Required, DataType(DataType.Password), StringLength(100, MinimumLength = 8)]
    public string Password { get; set; } = string.Empty;

    [
        Required,
        DataType(DataType.Password),
        Display(Name = "Confirm password"),
        Compare(nameof(Password), ErrorMessage = "The passwords do not match.")
    ]
    public string ConfirmPassword { get; set; } = string.Empty;

    [
        MustBeTrue(ErrorMessage = "You must agree to the Terms of Service and Privacy Notice."),
        Display(Name = "I agree to the Terms of Service and Privacy Notice")
    ]
    public bool AcceptTerms { get; set; }

    public string? ReturnUrl { get; set; }
}
