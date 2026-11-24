using Baladi.SharedContracts.Finance;
namespace Baladi.MunicipalityDesk.Models;
public sealed class TaxPayment
{
    public Guid Id { get; set; }
    public Guid ChargeId { get; set; }
    public PaymentOutcome Outcome { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset AttemptedAtUtc { get; set; }
    public bool SimulatedSucceeded { get; set; }
}
