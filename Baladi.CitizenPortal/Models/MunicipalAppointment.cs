using Baladi.SharedContracts.Appointments;
namespace Baladi.CitizenPortal.Models;
public sealed class MunicipalAppointment
{
    public Guid Id { get; set; }
    public string Reference { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Purpose { get; set; } = "";
    public DateTimeOffset PreferredAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public AppointmentStatus Status { get; set; }
    public DateTimeOffset? ScheduledAtUtc { get; set; }
    public string? AssignedStaffName { get; set; }
    public string? DecisionNote { get; set; }
    public long Version { get; set; }
    public DateTimeOffset? UpdatedAtUtc { get; set; }
    public string CitizenUserId { get; set; } = "";
}
