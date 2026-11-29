using System.Text.Json;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Messaging;
using Baladi.CitizenPortal.Models;
using Baladi.SharedContracts.Messages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Baladi.CitizenPortal.Services;

public interface ISandboxPaymentService
{
    decimal FixedFeeUsd { get; }
    Task<IReadOnlyList<ServicePayment>> ListForCitizenAsync(string citizenUserId, CancellationToken cancellationToken);
    Task<ServicePayment?> GetForReportAsync(Guid reportId, string citizenUserId, CancellationToken cancellationToken);
    Task<ServicePayment> CompleteSandboxPaymentAsync(Guid reportId, string citizenUserId, CancellationToken cancellationToken);
    Task<ServicePayment> IssueServiceInvoiceAsync(Guid serviceId, string citizenUserId, CancellationToken cancellationToken);
    Task<ServicePayment> IssueCatalogInvoiceAsync(string category, string reference, decimal amount, string currency, string citizenUserId, CancellationToken cancellationToken);
    Task<ServicePayment> ApplySandboxActionAsync(Guid paymentId, string citizenUserId, string action, CancellationToken cancellationToken);
    Task<ServicePayment?> GetOwnedAsync(Guid paymentId, string citizenUserId, CancellationToken cancellationToken);
}

public sealed class SandboxPaymentService : ISandboxPaymentService
{
    public decimal FixedFeeUsd => 5.00m;

    private readonly CitizenDbContext _db;
    private readonly RabbitMqOptions _rabbit;

    public SandboxPaymentService(CitizenDbContext db, IOptions<RabbitMqOptions> rabbit)
    {
        _db = db;
        _rabbit = rabbit.Value;
    }

    public async Task<IReadOnlyList<ServicePayment>> ListForCitizenAsync(string citizenUserId, CancellationToken cancellationToken)
    {
        return await _db.ServicePayments.AsNoTracking()
            .Where(payment => payment.CitizenUserId == citizenUserId)
            .OrderByDescending(payment => payment.CreatedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<ServicePayment?> GetForReportAsync(Guid reportId, string citizenUserId, CancellationToken cancellationToken)
    {
        return await _db.ServicePayments.AsNoTracking()
            .FirstOrDefaultAsync(payment => payment.ReportId == reportId && payment.CitizenUserId == citizenUserId, cancellationToken);
    }

    public async Task<ServicePayment> CompleteSandboxPaymentAsync(Guid reportId, string citizenUserId, CancellationToken cancellationToken)
    {
        var report = await _db.Reports.AsNoTracking()
            .FirstOrDefaultAsync(item => item.ReportId == reportId && item.CitizenUserId == citizenUserId, cancellationToken)
            ?? throw new InvalidOperationException("Complaint was not found for this account.");

        var existing = await _db.ServicePayments
            .FirstOrDefaultAsync(payment => payment.ReportId == reportId && payment.CitizenUserId == citizenUserId, cancellationToken);
        if (existing?.Status == "Paid")
        {
            return existing;
        }

        var payment = existing ?? new ServicePayment
        {
            PaymentId = Guid.NewGuid(),
            ReportId = report.ReportId,
            CitizenUserId = citizenUserId,
            Amount = FixedFeeUsd,
            Currency = "USD",
            Provider = "Sandbox",
            Category = Baladi.SharedContracts.Messages.PaymentCategories.MunicipalFee,
            ProviderMode = Baladi.SharedContracts.Messages.PaymentProviderModes.Sandbox,
            Status = "Pending",
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        payment.Status = "Paid";
        payment.ProviderReference = "SANDBOX-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        payment.CompletedAtUtc = DateTimeOffset.UtcNow;
        payment.Amount = FixedFeeUsd;

        if (existing is null)
        {
            _db.ServicePayments.Add(payment);
        }

        payment.Version += 1;
        payment.Description ??= "Complaint service fee";
        payment.ServiceName ??= "Complaint";
        Queue(payment);
        await _db.SaveChangesAsync(cancellationToken);
        return payment;
    }

    public async Task<ServicePayment> IssueServiceInvoiceAsync(Guid serviceId, string citizenUserId, CancellationToken cancellationToken)
    {
        var service = await _db.PublicServices.AsNoTracking()
            .FirstOrDefaultAsync(item => item.ServiceId == serviceId && item.IsActive, cancellationToken)
            ?? throw new InvalidOperationException("That municipal service is not published.");
        if (service.FeeAmount is not > 0 || string.IsNullOrWhiteSpace(service.FeeCurrency))
        {
            throw new InvalidOperationException("The municipality has not configured a fee for this service.");
        }

        var now = DateTimeOffset.UtcNow;
        var payment = new ServicePayment
        {
            PaymentId = Guid.NewGuid(),
            ServiceId = service.ServiceId,
            ServiceName = service.NameEn,
            Description = service.NameEn,
            InvoiceNumber = $"INV-{now:yyyy}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
            CitizenUserId = citizenUserId,
            Amount = service.FeeAmount.Value,
            Currency = service.FeeCurrency.ToUpperInvariant(),
            Status = "Issued",
            Provider = "Sandbox",
            Category = Baladi.SharedContracts.Messages.PaymentCategories.MunicipalFee,
            ProviderMode = Baladi.SharedContracts.Messages.PaymentProviderModes.Sandbox,
            Version = 1,
            CreatedAtUtc = now
        };
        _db.ServicePayments.Add(payment);
        Queue(payment);
        await _db.SaveChangesAsync(cancellationToken);
        return payment;
    }

    public async Task<ServicePayment> IssueCatalogInvoiceAsync(string category, string reference, decimal amount, string currency, string citizenUserId, CancellationToken cancellationToken)
    {
        if (amount <= 0 || string.IsNullOrWhiteSpace(currency) || string.IsNullOrWhiteSpace(reference))
        {
            throw new InvalidOperationException("The sandbox catalog did not return a bill.");
        }

        var now = DateTimeOffset.UtcNow;
        var payment = new ServicePayment
        {
            PaymentId = Guid.NewGuid(),
            ServiceName = category,
            Description = reference.Trim(),
            InvoiceNumber = $"INV-{now:yyyy}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
            CitizenUserId = citizenUserId,
            Amount = amount,
            Currency = currency.ToUpperInvariant(),
            Status = "Issued",
            Provider = "Sandbox",
            Category = category,
            ProviderMode = Baladi.SharedContracts.Messages.PaymentProviderModes.Sandbox,
            Version = 1,
            CreatedAtUtc = now
        };
        _db.ServicePayments.Add(payment);
        Queue(payment);
        await _db.SaveChangesAsync(cancellationToken);
        return payment;
    }

    public async Task<ServicePayment?> GetOwnedAsync(Guid paymentId, string citizenUserId, CancellationToken cancellationToken)
    {
        return await _db.ServicePayments.AsNoTracking()
            .FirstOrDefaultAsync(item => item.PaymentId == paymentId && item.CitizenUserId == citizenUserId, cancellationToken);
    }

    public async Task<ServicePayment> ApplySandboxActionAsync(Guid paymentId, string citizenUserId, string action, CancellationToken cancellationToken)
    {
        var payment = await _db.ServicePayments
            .FirstOrDefaultAsync(item => item.PaymentId == paymentId && item.CitizenUserId == citizenUserId, cancellationToken)
            ?? throw new InvalidOperationException("Invoice was not found for this account.");

        if (payment.Status == "Paid")
        {
            if (action == "simulate-success")
            {
                return payment;
            }

            throw new InvalidOperationException("This sandbox payment is already recorded as paid.");
        }

        payment.Status = action switch
        {
            "simulate-success" => "Paid",
            "simulate-decline" => "Declined",
            "simulate-cancel" => "Cancelled",
            _ => throw new InvalidOperationException("The sandbox did not accept that action.")
        };
        payment.CompletedAtUtc = DateTimeOffset.UtcNow;
        payment.Version += 1;
        if (payment.Status == "Paid")
        {
            payment.ProviderReference ??= "SANDBOX-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        }
        else if (payment.Status == "Declined")
        {
            payment.ProviderReference ??= "SANDBOX-DECLINED-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        }

        Queue(payment);
        await _db.SaveChangesAsync(cancellationToken);
        return payment;
    }

    private void Queue(ServicePayment payment)
    {
        var payload = new PaymentRecordPayload
        {
            PaymentId = payment.PaymentId,
            InvoiceNumber = payment.InvoiceNumber ?? payment.PaymentId.ToString("N")[..8],
            CitizenUserId = payment.CitizenUserId,
            ServiceId = payment.ServiceId,
            ServiceName = payment.ServiceName ?? "Complaint",
            Description = payment.Description ?? payment.ServiceName ?? "Sandbox payment",
            Amount = payment.Amount,
            Currency = payment.Currency,
            Status = payment.Status,
            Category = payment.Category,
            ProviderMode = payment.ProviderMode,
            ProviderReference = payment.ProviderReference,
            Version = payment.Version,
            UpdatedAtUtc = payment.CompletedAtUtc ?? payment.CreatedAtUtc
        };
        var operation = new CivicOperation
        {
            MessageId = Guid.NewGuid(),
            ReportId = payment.PaymentId,
            Kind = CivicOperationKinds.Payment,
            Version = payment.Version,
            Payload = JsonSerializer.Serialize(payload),
            UpdatedAtUtc = payload.UpdatedAtUtc
        };
        _db.OutboxMessages.Add(new OutboxMessage
        {
            MessageId = operation.MessageId,
            MessageType = nameof(CivicOperation),
            RoutingKey = _rabbit.CitizenOperationRoutingKey,
            Payload = JsonSerializer.Serialize(operation),
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
        var paymentEvent = new PaymentEvent
        {
            MessageId = Guid.NewGuid(),
            ReportId = payment.PaymentId,
            EventName = PaymentEvent.NameForStatus(payment.Status),
            ContractVersion = PaymentEvent.CurrentContractVersion,
            Version = payment.Version,
            Category = payment.Category,
            ProviderMode = payment.ProviderMode,
            ProviderName = payment.Provider,
            InvoiceNumber = payload.InvoiceNumber,
            CitizenUserId = payment.CitizenUserId,
            ServiceId = payment.ServiceId,
            ServiceName = payload.ServiceName,
            Description = payload.Description,
            Amount = payment.Amount,
            Currency = payment.Currency,
            Status = payment.Status,
            ProviderReference = payment.ProviderReference,
            OccurredAtUtc = payload.UpdatedAtUtc
        };
        _db.OutboxMessages.Add(new OutboxMessage
        {
            MessageId = paymentEvent.MessageId,
            MessageType = nameof(PaymentEvent),
            RoutingKey = _rabbit.PaymentEventRoutingKey,
            Payload = JsonSerializer.Serialize(paymentEvent),
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
    }
}