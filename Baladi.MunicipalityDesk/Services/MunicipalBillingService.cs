using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Json;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.ViewModels;
using Baladi.SharedContracts.Finance;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
namespace Baladi.MunicipalityDesk.Services;

public sealed class MunicipalBillingService(MunicipalityDbContext db, IDataProtectionProvider protection)
{
    private readonly IDataProtector _tokens = protection.CreateProtector("Baladi.IssueCharge.v1");
    public string IssueToken(string actor) => _tokens.Protect(actor + ":" + Guid.NewGuid());
    public async Task<Guid> IssueAsync(IssueTaxChargeViewModel model, string actor, CancellationToken token = default)
    {
        Validator.ValidateObject(model, new ValidationContext(model), true);
        Guid id;
        try
        {
            var parts = _tokens.Unprotect(model.SubmissionToken).Split(':');
            if (parts.Length != 2 || parts[0] != actor) throw new FormatException();
            id = Guid.Parse(parts[1]); FinanceValidation.Id(id);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        { throw new ValidationException("Invalid charge form; open a new form."); }
        var existing = await db.TaxCharges.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, token);
        if (existing is not null) return existing.Id;
        FinanceValidation.Money(model.Amount, model.Currency);
        if (!await db.BillingAccounts.AnyAsync(x => x.Id == model.BillingAccountId, token))
            throw new ValidationException("Choose a citizen with an activated billing profile.");
        var now = DateTimeOffset.UtcNow;
        var due = new DateTimeOffset(DateTime.SpecifyKind(model.DueAtUtc!.Value, DateTimeKind.Utc));
        if (due < now) throw new ValidationException("Due date must be in the future (UTC).");
        var item = new TaxCharge
        {
            Id = id, BillingAccountId = model.BillingAccountId, Reference = "BAL-TAX-" + id.ToString("N"),
            Kind = model.Kind, Description = model.Description.Trim(), Amount = model.Amount, Currency = model.Currency,
            DueAtUtc = due, IssuedAtUtc = now, Status = ChargeStatus.Unpaid, Version = 1, IssuedByStaffId = actor
        };
        db.TaxCharges.Add(item); Queue(Snapshot(item, Guid.NewGuid()));
        await db.SaveChangesAsync(token); return id;
    }
    public async Task VoidAsync(Guid id, VoidTaxChargeViewModel model, string actor, CancellationToken token = default)
    {
        Validator.ValidateObject(model, new ValidationContext(model), true);
        var item = await db.TaxCharges.SingleOrDefaultAsync(x => x.Id == id, token) ?? throw new KeyNotFoundException();
        if (item.Status != ChargeStatus.Unpaid) throw new ValidationException("Only an unpaid charge can be voided.");
        if (item.Version != model.ExpectedVersion) throw new DbUpdateConcurrencyException("Charge changed; refresh before voiding.");
        item.Status = ChargeStatus.Voided; item.VoidedByStaffId = actor; item.VoidReason = model.Reason.Trim(); item.Version++;
        Queue(Snapshot(item, Guid.NewGuid())); await db.SaveChangesAsync(token);
    }
    public async Task<string> ReceiveAccountAsync(BillingAccountPublished m, CancellationToken token = default)
    {
        FinanceValidation.Id(m.MessageId); FinanceValidation.Id(m.AggregateId);
        FinanceValidation.Text(m.FullName, 200); FinanceValidation.Text(m.Email, 256);
        if (await db.FinanceInbox.AnyAsync(x => x.MessageId == m.MessageId, token)) return "Duplicate";
        var account = await db.BillingAccounts.SingleOrDefaultAsync(x => x.Id == m.AggregateId, token);
        if (account is null) db.BillingAccounts.Add(new BillingAccount { Id = m.AggregateId, FullName = m.FullName, Email = m.Email });
        else if (account.FullName != m.FullName || account.Email != m.Email) throw new ValidationException("Conflicting billing profile.");
        Receipt(m.MessageId); await SaveReceiptAsync(token); return "Received";
    }
    public async Task<string> ReceivePaymentAsync(TaxPaymentSubmitted m, CancellationToken token = default)
    {
        FinanceValidation.Id(m.MessageId); FinanceValidation.Id(m.AggregateId); FinanceValidation.Id(m.PaymentId);
        FinanceValidation.Id(m.BillingAccountId); FinanceValidation.Money(m.Amount, m.Currency);
        if (m.AttemptedAtUtc == default || m.AttemptedAtUtc.Offset != TimeSpan.Zero || m.AttemptedAtUtc > DateTimeOffset.UtcNow.AddMinutes(5))
            throw new ValidationException("Invalid payment time.");
        var previous = await db.TaxPayments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == m.PaymentId, token);
        if (previous is not null)
        {
            if (previous.ChargeId != m.AggregateId || previous.SimulatedSucceeded != m.SimulatedSucceeded
                || previous.AttemptedAtUtc != m.AttemptedAtUtc)
                throw new ValidationException("Conflicting payment identity.");
            return "Duplicate";
        }
        var charge = await db.TaxCharges.SingleOrDefaultAsync(x => x.Id == m.AggregateId, token)
            ?? throw new InvalidOperationException("Charge not present yet; retry payment.");
        if (charge.BillingAccountId != m.BillingAccountId || charge.Amount != m.Amount || charge.Currency != m.Currency)
            throw new ValidationException("Payment does not match charge.");
        var outcome = charge.Status != ChargeStatus.Unpaid ? PaymentOutcome.Rejected
            : m.SimulatedSucceeded ? PaymentOutcome.Accepted : PaymentOutcome.Declined;
        var reason = outcome switch
        {
            PaymentOutcome.Accepted => "Simulated payment accepted. No real money was collected.",
            PaymentOutcome.Declined => "Simulated gateway declined payment. You can try again.",
            _ => "Charge is already paid or voided; no further payment accepted."
        };
        if (outcome == PaymentOutcome.Accepted) charge.Status = ChargeStatus.Paid;
        charge.Version++;
        db.TaxPayments.Add(new TaxPayment { Id = m.PaymentId, ChargeId = charge.Id, Outcome = outcome,
            Reason = reason, AttemptedAtUtc = m.AttemptedAtUtc, SimulatedSucceeded = m.SimulatedSucceeded });
        Queue(Snapshot(charge, m.PaymentId, m.PaymentId, outcome, reason));
        await SaveReceiptAsync(token); return outcome.ToString();
    }
    private void Receipt(Guid id) => db.FinanceInbox.Add(new FinanceInbox { MessageId = id, ProcessedAtUtc = DateTimeOffset.UtcNow });
    private async Task SaveReceiptAsync(CancellationToken token)
    {
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateException ex) { throw new DbUpdateConcurrencyException("Retry finance processing against fresh state.", ex); }
    }
    private static TaxChargeChanged Snapshot(TaxCharge c, Guid messageId, Guid? payment = null,
        PaymentOutcome? outcome = null, string? reason = null) => new(messageId, c.Id, c.BillingAccountId,
            c.Reference, c.Kind, c.Description, c.Amount, c.Currency, c.DueAtUtc, c.IssuedAtUtc, c.Status, c.Version, payment, outcome, reason);
    private void Queue(TaxChargeChanged m) => db.OutboxMessages.Add(new OutboxMessage
    {
        MessageId = m.MessageId, MessageType = nameof(TaxChargeChanged), RoutingKey = FinanceRoutes.Charge,
        Payload = JsonSerializer.Serialize(m), CreatedAtUtc = DateTimeOffset.UtcNow
    });
}
