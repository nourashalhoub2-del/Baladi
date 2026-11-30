using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Json;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Models;
using Baladi.CitizenPortal.ViewModels;
using Baladi.SharedContracts.Finance;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
namespace Baladi.CitizenPortal.Services;
public sealed class CitizenBillingService(CitizenDbContext db, IDataProtectionProvider protection, IDemoPaymentGateway gateway)
{
    private readonly IDataProtector _tokens = protection.CreateProtector("Baladi.TaxPayment.v1");
    public string PaymentToken(string user, Guid chargeId) => _tokens.Protect($"{user}:{chargeId}:{Guid.NewGuid()}");
    public async Task ActivateAsync(string userId, CancellationToken token = default)
    {
        if (await db.BillingAccounts.AnyAsync(x => x.CitizenUserId == userId, token)) return;
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == userId, token) ?? throw new KeyNotFoundException();
        var account = new BillingAccount { Id = Guid.NewGuid(), CitizenUserId = userId, FullName = user.FullName, Email = user.Email ?? "" };
        FinanceValidation.Text(account.FullName, 200); FinanceValidation.Text(account.Email, 256);
        db.BillingAccounts.Add(account);
        var m = new BillingAccountPublished(account.Id, account.Id, account.FullName, account.Email);
        db.OutboxMessages.Add(new OutboxMessage { MessageId = m.MessageId, MessageType = nameof(BillingAccountPublished),
            RoutingKey = FinanceRoutes.Account, Payload = JsonSerializer.Serialize(m), CreatedAtUtc = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(token);
    }
    public async Task<TaxCharge?> OwnChargeAsync(string user, Guid id, CancellationToken token = default)
        => await db.TaxCharges.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id
            && db.BillingAccounts.Any(a => a.Id == c.BillingAccountId && a.CitizenUserId == user), token);
    public async Task PayAsync(string user, Guid id, PayTaxViewModel model, CancellationToken token = default)
    {
        Validator.ValidateObject(model, new ValidationContext(model), true);
        Guid attempt;
        try
        {
            var parts = _tokens.Unprotect(model.PaymentToken).Split(':');
            if (parts.Length != 3 || parts[0] != user || Guid.Parse(parts[1]) != id) throw new FormatException();
            attempt = Guid.Parse(parts[2]); FinanceValidation.Id(attempt);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        { throw new ValidationException("Invalid payment form; open a new payment page."); }
        var owned = await OwnChargeAsync(user, id, token) ?? throw new KeyNotFoundException();
        if (await db.TaxPayments.AnyAsync(x => x.Id == attempt && x.ChargeId == id, token)) return;
        var charge = await db.TaxCharges.SingleAsync(x => x.Id == owned.Id, token);
        if (charge.Status != ChargeStatus.Unpaid || charge.PendingPaymentId is not null)
            throw new ValidationException("Charge is paid, voided, or already waiting for payment confirmation.");
        var approved = await gateway.AuthorizeAsync(model.Simulation, token);
        var now = DateTimeOffset.UtcNow;
        var m = new TaxPaymentSubmitted(attempt, id, charge.BillingAccountId, attempt, charge.Amount, charge.Currency, approved, now);
        db.TaxPayments.Add(new TaxPayment { Id = attempt, ChargeId = id, Outcome = PaymentOutcome.Pending,
            AttemptedAtUtc = now, SimulatedSucceeded = approved });
        charge.PendingPaymentId = attempt; charge.LocalRevision++;
        db.OutboxMessages.Add(new OutboxMessage { MessageId = m.MessageId, MessageType = nameof(TaxPaymentSubmitted),
            RoutingKey = FinanceRoutes.Payment, Payload = JsonSerializer.Serialize(m), CreatedAtUtc = now });
        await db.SaveChangesAsync(token);
    }
    public async Task<string> ReceiveChargeAsync(TaxChargeChanged m, CancellationToken token = default)
    {
        FinanceValidation.Id(m.MessageId); FinanceValidation.Id(m.AggregateId); FinanceValidation.Id(m.BillingAccountId);
        FinanceValidation.Text(m.Reference, 50); FinanceValidation.Text(m.Description, 500); FinanceValidation.Money(m.Amount, m.Currency);
        if (m.Version < 1 || !Enum.IsDefined(m.Status) || !Enum.IsDefined(m.Kind)
            || m.IssuedAtUtc == default || m.DueAtUtc < m.IssuedAtUtc || m.DueAtUtc.Offset != TimeSpan.Zero
            || m.IssuedAtUtc.Offset != TimeSpan.Zero || (m.PaymentId.HasValue != m.Outcome.HasValue)
            || (m.Outcome is { } outcome && (outcome == PaymentOutcome.Pending || !Enum.IsDefined(outcome)))
            || m.OutcomeReason?.Length > 200)
            throw new ValidationException("Invalid charge snapshot.");
        if (await db.FinanceInbox.AnyAsync(x => x.MessageId == m.MessageId, token)) return "Duplicate";
        if (!await db.BillingAccounts.AnyAsync(x => x.Id == m.BillingAccountId, token))
            throw new InvalidOperationException("Billing account missing; retry charge.");
        var c = await db.TaxCharges.SingleOrDefaultAsync(x => x.Id == m.AggregateId, token);
        if (c is null)
        {
            c = new TaxCharge { Id = m.AggregateId, BillingAccountId = m.BillingAccountId, Reference = m.Reference,
                Kind = m.Kind, Description = m.Description, Amount = m.Amount, Currency = m.Currency,
                DueAtUtc = m.DueAtUtc, IssuedAtUtc = m.IssuedAtUtc };
            db.TaxCharges.Add(c);
        }
        else if (c.BillingAccountId != m.BillingAccountId || c.Amount != m.Amount || c.Currency != m.Currency
            || c.Reference != m.Reference || c.Kind != m.Kind || c.Description != m.Description
            || c.IssuedAtUtc != m.IssuedAtUtc || c.DueAtUtc != m.DueAtUtc)
            throw new ValidationException("Conflicting immutable charge information.");
        if (m.PaymentId is { } receiptId) FinanceValidation.Id(receiptId);
        if ((m.Outcome == PaymentOutcome.Accepted && m.Status != ChargeStatus.Paid)
            || (m.Outcome == PaymentOutcome.Declined && m.Status != ChargeStatus.Unpaid)
            || (m.Outcome == PaymentOutcome.Rejected && m.Status == ChargeStatus.Unpaid))
            throw new ValidationException("Payment outcome does not match charge state.");
        if (m.Version > c.Version && c.Status != ChargeStatus.Unpaid && c.Status != m.Status)
            throw new ValidationException("A finalized charge cannot change state.");
        if (c.Version == m.Version && c.Status != m.Status) throw new ValidationException("Conflicting charge version.");
        if (m.Version > c.Version) { c.Status = m.Status; c.Version = m.Version; }
        // Record every attempt outcome even if a newer charge snapshot arrived first.
        if (m.PaymentId is { } paymentId)
        {
            var payment = await db.TaxPayments.SingleOrDefaultAsync(x => x.Id == paymentId && x.ChargeId == c.Id, token)
                ?? throw new InvalidOperationException("Payment attempt not found; retry response.");
            if (payment.Outcome != PaymentOutcome.Pending && payment.Outcome != m.Outcome)
                throw new ValidationException("Conflicting payment outcome.");
            payment.Outcome = m.Outcome!.Value; payment.Reason = m.OutcomeReason;
            if (c.PendingPaymentId == paymentId) c.PendingPaymentId = null;
        }
        c.LocalRevision++;
        db.FinanceInbox.Add(new FinanceInbox { MessageId = m.MessageId, ProcessedAtUtc = DateTimeOffset.UtcNow });
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateException ex) { throw new DbUpdateConcurrencyException("Retry charge processing with fresh state.", ex); }
        return "Applied";
    }
}
