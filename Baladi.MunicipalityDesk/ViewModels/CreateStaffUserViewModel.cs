using System.ComponentModel.DataAnnotations;

namespace Baladi.MunicipalityDesk.ViewModels;

public sealed class CreateStaffUserViewModel
{
    [Required, Display(Name = "Full name")]
    [StringLength(200, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required, Display(Name = "Role")]
    public string Role { get; set; } = "Staff";

    [Required, DataType(DataType.Password), StringLength(100, MinimumLength = 8)]
    public string Password { get; set; } = string.Empty;

    [Required, DataType(DataType.Password), Compare(nameof(Password))]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;
}