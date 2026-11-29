namespace Baladi.MunicipalityDesk.Models;

public class MunicipalOffice
{
    public Guid OfficeId { get; set; }
    public string NameEn { get; set; } = string.Empty;
    public string NameAr { get; set; } = string.Empty;
    public string NameFr { get; set; } = string.Empty;
    public string AddressEn { get; set; } = string.Empty;
    public string AddressAr { get; set; } = string.Empty;
    public string AddressFr { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public class MunicipalOfficeHour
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

public class MunicipalOfficeClosure
{
    public Guid ClosureId { get; set; }
    public Guid OfficeId { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; } = string.Empty;
}

public class MunicipalAppointment
{
    public Guid AppointmentId { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string CitizenUserId { get; set; } = string.Empty;
    public string? CitizenName { get; set; }
    public Guid ServiceId { get; set; }
    public string ServiceName { get; set; } = string.Empty;
    public Guid OfficeId { get; set; }
    public DateTimeOffset StartsAtUtc { get; set; }
    public DateTimeOffset EndsAtUtc { get; set; }
    public string Status { get; set; } = "Requested";
    public string? Notes { get; set; }
    public string? Reason { get; set; }
    public long Version { get; set; } = 1;
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public class MunicipalPayment
{
    public Guid PaymentId { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public string CitizenUserId { get; set; } = string.Empty;
    public string ServiceName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string Category { get; set; } = "municipal-fee";
    public string ProviderMode { get; set; } = "sandbox";
    public string? ProviderReference { get; set; }
    public long Version { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public class MunicipalApplication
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

public class AssistantTurn
{
    public Guid TurnId { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string Role { get; set; } = "user";
    public string Text { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
}