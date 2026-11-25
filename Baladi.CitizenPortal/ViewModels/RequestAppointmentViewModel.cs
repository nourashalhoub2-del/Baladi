using System.ComponentModel.DataAnnotations;
using Baladi.SharedContracts.Appointments;
namespace Baladi.CitizenPortal.ViewModels;
public sealed class RequestAppointmentViewModel
{
    [Required] public string SubmissionToken { get; set; } = "";
    [Required, StringLength(500)] public string Purpose { get; set; } = "";
    [Required, Display(Name = "Preferred visit (UTC)")] public DateTime? PreferredAtUtc { get; set; } = AppointmentRules.DefaultSlot();
}
