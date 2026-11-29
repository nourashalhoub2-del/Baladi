namespace Baladi.CitizenPortal.Models;

public class CitizenAppointment
{
    public Guid AppointmentId { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string CitizenUserId { get; set; } = string.Empty;
    public Guid ServiceId { get; set; }
    public string ServiceName { get; set; } = string.Empty;
    public Guid OfficeId { get; set; }
    public string OfficeName { get; set; } = string.Empty;
    public DateTimeOffset StartsAtUtc { get; set; }
    public DateTimeOffset EndsAtUtc { get; set; }
    public string Status { get; set; } = "Requested";
    public string? Notes { get; set; }
    public long Version { get; set; } = 1;
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public class ServiceApplication
{
    public Guid ApplicationId { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string CitizenUserId { get; set; } = string.Empty;
    public Guid ServiceId { get; set; }
    public string ServiceName { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string Status { get; set; } = "Submitted";
    public long Version { get; set; } = 1;
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public class PublicOffice
{
    public Guid OfficeId { get; set; }
    public string NameEn { get; set; } = string.Empty;
    public string NameAr { get; set; } = string.Empty;
    public string NameFr { get; set; } = string.Empty;
    public string AddressEn { get; set; } = string.Empty;
    public string AddressAr { get; set; } = string.Empty;
    public string AddressFr { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}

public class PublicOfficeHour
{
    public Guid HourId { get; set; }
    public Guid OfficeId { get; set; }
    public int DayOfWeek { get; set; }
    public bool IsClosed { get; set; }
    public string Opens { get; set; } = "08:30";
    public string Closes { get; set; } = "14:30";
    public string? BreakStarts { get; set; }
    public string? BreakEnds { get; set; }
    public int SlotMinutes { get; set; } = 30;
    public int Capacity { get; set; } = 1;
}

public class PublicOfficeClosure
{
    public Guid ClosureId { get; set; }
    public Guid OfficeId { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; } = string.Empty;
}

public class ScheduleMarker
{
    public int Id { get; set; } = 1;
    public long Version { get; set; }
}

public class AssistantTurn
{
    public Guid TurnId { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string Role { get; set; } = "user";
    public string Text { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
}