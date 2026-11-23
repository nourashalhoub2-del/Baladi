using System.ComponentModel.DataAnnotations;

namespace Baladi.MunicipalityDesk.ViewModels;

public sealed class AddCaseNoteViewModel
{
    public Guid ReportId { get; set; }

    [Required(ErrorMessage = "Enter a note.")]
    [StringLength(4000, MinimumLength = 1, ErrorMessage = "Notes must be between 1 and 4,000 characters.")]
    [Display(Name = "Internal note")]
    public string Content { get; set; } = string.Empty;
}