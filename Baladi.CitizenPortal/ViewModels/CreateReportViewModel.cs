using System.ComponentModel.DataAnnotations;
using Baladi.SharedContracts;

namespace Baladi.CitizenPortal.ViewModels;

public class CreateReportViewModel
{
    public IFormFile? Photo { get; set; }

    [Required(ErrorMessage = "Please open a new report form and try again.")]
    public string SubmissionToken { get; set; } = string.Empty;

    public static IReadOnlyList<string> Categories => ComplaintCategoryCatalog.Categories;

    [Required(ErrorMessage = "Please select a category.")]
    [StringLength(100, ErrorMessage = "Category must be 100 characters or fewer.")]
    [CustomValidation(typeof(CreateReportViewModel), nameof(ValidateCategory))]
    public string Category { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please describe the problem.")]
    [StringLength(2000, ErrorMessage = "Description must be 2,000 characters or fewer.")]
    public string Description { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please enter the location.")]
    [StringLength(500, ErrorMessage = "Location must be 500 characters or fewer.")]
    public string Location { get; set; } = string.Empty;

    [StringLength(100)]
    public string? SuggestedDepartment { get; set; }

    [Range(-90, 90)]
    public double? Latitude { get; set; }

    [Range(-180, 180)]
    public double? Longitude { get; set; }

    public static ValidationResult? ValidateCategory(string? category)
    {
        // Required handles empty input. This check also rejects a tampered dropdown.
        return string.IsNullOrWhiteSpace(category) || Categories.Contains(category)
            ? ValidationResult.Success
            : new ValidationResult("Please select a category from the available options.");
    }
}
