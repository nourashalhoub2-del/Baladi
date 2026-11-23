using System.ComponentModel.DataAnnotations;

namespace Baladi.CitizenPortal.ViewModels;

public sealed class EditReportViewModel
{
    public Guid ReportId { get; set; }

    [Required]
    public long ExpectedVersion { get; set; }

    public string CaseNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please select a category.")]
    [StringLength(100)]
    [CustomValidation(typeof(CreateReportViewModel), nameof(CreateReportViewModel.ValidateCategory))]
    public string Category { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please describe the problem.")]
    [StringLength(2000)]
    public string Description { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please enter the location.")]
    [StringLength(500)]
    public string Location { get; set; } = string.Empty;
}