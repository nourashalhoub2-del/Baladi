using System.ComponentModel.DataAnnotations;
namespace Baladi.SharedContracts.Finance;
public enum ChargeKind { Tax, Fee }
public enum ChargeStatus { Unpaid, Paid, Voided }
public enum PaymentOutcome { Pending, Accepted, Declined, Rejected }
public static class FinanceRoutes
{
    public const string MunicipalQueue = "municipality.finance.queue";
    public const string CitizenQueue = "citizen.finance.queue";
    public const string Account = "billing.account.published";
    public const string Charge = "tax.charge.changed";
    public const string Payment = "tax.payment.submitted";
}
public sealed record BillingAccountPublished(Guid MessageId, Guid AggregateId, string FullName, string Email);
public sealed record TaxChargeChanged(Guid MessageId, Guid AggregateId, Guid BillingAccountId,
    string Reference, ChargeKind Kind, string Description, decimal Amount, string Currency,
    DateTimeOffset DueAtUtc, DateTimeOffset IssuedAtUtc, ChargeStatus Status, long Version,
    Guid? PaymentId = null, PaymentOutcome? Outcome = null, string? OutcomeReason = null);
public sealed record TaxPaymentSubmitted(Guid MessageId, Guid AggregateId, Guid BillingAccountId,
    Guid PaymentId, decimal Amount, string Currency, bool SimulatedSucceeded, DateTimeOffset AttemptedAtUtc);
public static class FinanceValidation
{
    public static void Id(Guid id) { if (id == Guid.Empty) throw new ValidationException("Invalid billing identifier."); }
    public static void Text(string? text, int max)
    { if (string.IsNullOrWhiteSpace(text) || text.Length > max) throw new ValidationException("Invalid billing text."); }
    public static void Money(decimal amount, string currency)
    {
        if (amount <= 0 || amount > 1000000000m || decimal.Round(amount, 2) != amount
            || currency is not ("USD" or "LBP")) throw new ValidationException("Invalid amount or currency.");
    }
}
