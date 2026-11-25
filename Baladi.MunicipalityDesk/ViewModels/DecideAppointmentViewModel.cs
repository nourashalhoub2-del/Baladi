using System.ComponentModel.DataAnnotations;
using Baladi.SharedContracts.Appointments;
using Baladi.MunicipalityDesk.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
namespace Baladi.MunicipalityDesk.ViewModels;
public sealed class DecideAppointmentViewModel
{
    [Required, Range(0, long.MaxValue)] public long? ExpectedVersion { get; set; }
    [EnumDataType(typeof(AppointmentDecision))] public AppointmentDecision Decision { get; set; }
    public string? AssignedStaffId { get; set; }
    [Display(Name = "New visit time (UTC)")] public DateTime? ScheduledAtUtc { get; set; }
    [Required, StringLength(500)] public string Note { get; set; } = "";
    [BindNever] public MunicipalAppointment? Appointment { get; set; }
    [BindNever] public IReadOnlyList<SelectListItem> Employees { get; set; } = [];
}
