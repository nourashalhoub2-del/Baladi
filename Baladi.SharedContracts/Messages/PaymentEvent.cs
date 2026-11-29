namespace Baladi.SharedContracts.Messages;

/// <summary>
/// Version 1 payment event. ReportId is the payment id so the existing publisher can set the correlation id.
/// </summary>
public sealed class PaymentEvent
{
    public const int CurrentContractVersion = 1;

    public required Guid MessageId { get; init; }
    public required Guid ReportId { get; init; }
    public required string EventName { get; init; }
    public required int ContractVersion { get; init; }
    public required long Version { get; init; }
    public required string Category { get; init; }
    public required string ProviderMode { get; init; }
    public required string ProviderName { get; init; }
    public required string InvoiceNumber { get; init; }
    public required string CitizenUserId { get; init; }
    public Guid? ServiceId { get; init; }
    public required string ServiceName { get; init; }
    public required string Description { get; init; }
    public required decimal Amount { get; init; }
    public required string Currency { get; init; }
    public required string Status { get; init; }
    public string? ProviderReference { get; init; }
    public required DateTimeOffset OccurredAtUtc { get; init; }

    public static string NameForStatus(string status) => status switch
    {
        "Issued" => PaymentEventNames.InvoiceCreated,
        "Pending" => PaymentEventNames.PaymentInitiated,
        "Paid" => PaymentEventNames.PaymentSucceeded,
        "Declined" => PaymentEventNames.PaymentFailed,
        "Cancelled" => PaymentEventNames.PaymentCancelled,
        _ => PaymentEventNames.InvoiceStatusChanged
    };
}

public static class PaymentEventNames
{
    public const string PaymentInitiated = "PaymentInitiated";
    public const string PaymentSucceeded = "PaymentSucceeded";
    public const string PaymentFailed = "PaymentFailed";
    public const string PaymentCancelled = "PaymentCancelled";
    public const string InvoiceCreated = "InvoiceCreated";
    public const string InvoiceStatusChanged = "InvoiceStatusChanged";
}

public static class PaymentCategories
{
    public const string MunicipalFee = "municipal-fee";
    public const string Tax = "tax";
    public const string Electricity = "electricity";
    public const string Water = "water";
    public const string Other = "other";
}

public static class PaymentProviderModes
{
    public const string Sandbox = "sandbox";
    public const string Unavailable = "unavailable";
    public const string Live = "live";
}
