using System.ComponentModel.DataAnnotations;

namespace CCIScovery.Web.Models.ViewModels;

public sealed class LoginViewModel
{
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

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
    public string Email { get; set; } = string.Empty;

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
        Range(
            typeof(bool),
            "true",
            "true",
            ErrorMessage = "You must agree to the Terms of Service and Privacy Notice."
        ),
        Display(Name = "I agree to the Terms of Service and Privacy Notice")
    ]
    public bool AcceptTerms { get; set; }

    public string? ReturnUrl { get; set; }
}
