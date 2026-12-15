using System.ComponentModel.DataAnnotations;
using Baladi.MunicipalityDesk.Models;
using Baladi.SharedContracts.Enums;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Baladi.MunicipalityDesk.ViewModels;

public sealed class UpdateCaseStatusViewModel
{
    // The controller supplies identity from the route and display data from SQL, never form fields.
    [BindNever]
    public Guid ReportId { get; set; }

    [Required]
    [EnumDataType(typeof(ReportStatus))]
    [Display(Name = "New status")]
    public ReportStatus? NewStatus { get; set; }

    [Required]
    [Range(0, long.MaxValue)]
    public long? ExpectedVersion { get; set; }

    [BindNever]
    public MunicipalCase? Case { get; set; }

    [BindNever]
    public IReadOnlyList<ReportStatus> AllowedStatuses { get; set; } = [];
}
