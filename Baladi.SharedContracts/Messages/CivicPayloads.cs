namespace Baladi.SharedContracts.Messages;

public sealed class PaymentRecordPayload
{
    public Guid PaymentId { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public string CitizenUserId { get; set; } = string.Empty;
    public Guid? ServiceId { get; set; }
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

public sealed class AppointmentRequestPayload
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
    public string? Notes { get; set; }
    public string Action { get; set; } = "book";
    public long Version { get; set; }
}

public sealed class AppointmentDecisionPayload
{
    public Guid AppointmentId { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public DateTimeOffset StartsAtUtc { get; set; }
    public DateTimeOffset EndsAtUtc { get; set; }
    public long Version { get; set; }
}

public sealed class ServiceApplicationPayload
{
    public Guid ApplicationId { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string CitizenUserId { get; set; } = string.Empty;
    public Guid ServiceId { get; set; }
    public string ServiceName { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string Status { get; set; } = "Submitted";
    public long Version { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class OfficeSchedulePayload
{
    public long Version { get; set; }
    public List<OfficePayload> Offices { get; set; } = [];
    public List<OfficeHourPayload> Hours { get; set; } = [];
    public List<OfficeClosurePayload> Closures { get; set; } = [];
}

public sealed class OfficePayload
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

public sealed class OfficeHourPayload
{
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

public sealed class OfficeClosurePayload
{
    public Guid OfficeId { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; } = string.Empty;
}