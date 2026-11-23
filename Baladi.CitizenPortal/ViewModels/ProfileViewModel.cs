using System.ComponentModel.DataAnnotations;

namespace Baladi.CitizenPortal.ViewModels;

public sealed class ProfileViewModel
{
    [Required, Display(Name = "Full name")]
    [StringLength(200, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress, Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;

    [Phone, Display(Name = "Phone number")]
    public string? PhoneNumber { get; set; }
}