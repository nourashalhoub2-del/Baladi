namespace Baladi.CitizenPortal.Models;

/// <summary>
/// Sandbox municipal service fee. Card numbers are never accepted or stored.
/// </summary>
public class ServicePayment
{
    public Guid PaymentId { get; set; }
    public Guid? ReportId { get; set; }
    public Report? Report { get; set; }
    public Guid? ServiceId { get; set; }
    public string? InvoiceNumber { get; set; }
    public string? Description { get; set; }
    public string? ServiceName { get; set; }
    public required string CitizenUserId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    public string Status { get; set; } = "Pending";
    public string Provider { get; set; } = "Sandbox";
    public string Category { get; set; } = "municipal-fee";
    public string ProviderMode { get; set; } = "sandbox";
    public string? ProviderReference { get; set; }
    public long Version { get; set; } = 1;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
}