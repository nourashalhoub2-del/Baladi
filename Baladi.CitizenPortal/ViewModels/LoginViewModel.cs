using System.ComponentModel.DataAnnotations;

namespace Baladi.CitizenPortal.ViewModels;

public sealed class LoginViewModel
{
    [Required(ErrorMessage = "Please enter your email."), EmailAddress(ErrorMessage = "Please enter a valid email address.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please enter your password."), DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [Display(Name = "Remember me")]
    public bool RememberMe { get; set; }

    [Required]
    [RegularExpression("^(en|ar|fr)$")]
    [Display(Name = "Website language")]
    public string Language { get; set; } = "en";
}