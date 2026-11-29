using System.ComponentModel.DataAnnotations;

namespace Baladi.CitizenPortal.ViewModels;

public sealed class RegisterViewModel
{
    [Required(ErrorMessage = "Please enter your full name."), Display(Name = "Full name")]
    [StringLength(200, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please enter your email."), EmailAddress(ErrorMessage = "Please enter a valid email address."), Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please enter your password."), DataType(DataType.Password), StringLength(100, MinimumLength = 8)]
    public string Password { get; set; } = string.Empty;

    [Required, DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;

    [Required]
    [RegularExpression("^(en|ar|fr)$")]
    [Display(Name = "Website language")]
    public string Language { get; set; } = "en";
}