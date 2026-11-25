using System.ComponentModel.DataAnnotations;
namespace Baladi.SharedContracts.Appointments;
public enum AppointmentStatus { Submitted, Approved, Rejected, Rescheduled }
public enum AppointmentDecision { Approve, Reject, Reschedule }
public static class AppointmentRoutes
{
    public const string MunicipalQueue = "municipality.appointments.queue";
    public const string CitizenQueue = "citizen.appointments.queue";
    public const string Requested = "appointment.requested";
    public const string Changed = "appointment.changed";
}
public sealed record AppointmentRequested(Guid MessageId, Guid AggregateId, string FullName, string Email,
    string Purpose, DateTimeOffset PreferredAtUtc, DateTimeOffset CreatedAtUtc);
public sealed record AppointmentChanged(Guid MessageId, Guid AggregateId, AppointmentStatus AppointmentStatus,
    DateTimeOffset? ScheduledAtUtc, string? AssignedStaffName, string DecisionNote, long Version, DateTimeOffset UpdatedAtUtc);
public static class AppointmentRules
{
    public static void Id(Guid id) { if (id == Guid.Empty) throw new ValidationException("Invalid appointment identifier."); }
    public static void Text(string? value, int length)
    { if (string.IsNullOrWhiteSpace(value) || value.Length > length) throw new ValidationException("Invalid appointment text."); }
    public static void ValidateSlot(DateTimeOffset value, DateTimeOffset now)
    {
        if (value.Offset != TimeSpan.Zero || value <= now || value > now.AddDays(365)
            || value.Minute % 30 != 0 || value.Ticks % TimeSpan.TicksPerMinute != 0)
            throw new ValidationException("Choose a future UTC time within one year, on the hour or half-hour. Visits last 30 minutes.");
    }
    public static DateTime DefaultSlot() => DateTime.UtcNow.Date.AddDays(1).AddHours(9);
    public static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
