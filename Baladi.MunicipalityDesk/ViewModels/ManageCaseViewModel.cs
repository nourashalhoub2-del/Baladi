using System.ComponentModel.DataAnnotations;
using Baladi.SharedContracts.Enums;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
namespace Baladi.MunicipalityDesk.ViewModels;
public sealed class ManageCaseViewModel
{
    public Guid ReportId { get; set; }
    [BindNever] public string CaseNumber { get; set; } = "";
    [Required, Range(0, long.MaxValue)] public long? ExpectedVersion { get; set; }
    [EnumDataType(typeof(CasePriority))] public CasePriority Priority { get; set; } = CasePriority.Normal;
    public Guid? DepartmentId { get; set; }
    public string? AssignedStaffId { get; set; }
    public Guid? CrewId { get; set; }
    [Display(Name = "Scheduled visit (UTC)")] public DateTime? ScheduledForUtc { get; set; }
    [Display(Name = "Resolution deadline (UTC)")] public DateTime? SlaDueAtUtc { get; set; }
    [BindNever] public IReadOnlyList<SelectListItem> Departments { get; set; } = [];
    [BindNever] public IReadOnlyList<SelectListItem> Employees { get; set; } = [];
    [BindNever] public IReadOnlyList<SelectListItem> Crews { get; set; } = [];
}
