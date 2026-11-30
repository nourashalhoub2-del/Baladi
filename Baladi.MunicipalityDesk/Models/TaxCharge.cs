using Baladi.SharedContracts.Finance;
namespace Baladi.MunicipalityDesk.Models;
public sealed class TaxCharge
{
    public Guid Id { get; set; }
    public Guid BillingAccountId { get; set; }
    public string Reference { get; set; } = "";
    public ChargeKind Kind { get; set; }
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    public DateTimeOffset DueAtUtc { get; set; }
    public DateTimeOffset IssuedAtUtc { get; set; }
    public ChargeStatus Status { get; set; }
    public long Version { get; set; }
    public string IssuedByStaffId { get; set; } = "";
    public string? VoidedByStaffId { get; set; }
    public string? VoidReason { get; set; }
}
