using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Services;
using Baladi.CitizenPortal.ViewModels;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Services;
using Baladi.MunicipalityDesk.ViewModels;
using Baladi.SharedContracts.Finance;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

static class BillingChecks
{
    public static async Task Run(Action<bool, string> check)
    {
        async Task Reject(Func<Task> action, string name)
        {
            try { await action(); throw new Exception("Expected validation: " + name); }
            catch (ValidationException) { check(true, name); }
        }
        var citizenOptions = new DbContextOptionsBuilder<CitizenDbContext>().UseInMemoryDatabase("billing-citizen-" + Guid.NewGuid()).Options;
        var municipalOptions = new DbContextOptionsBuilder<MunicipalityDbContext>().UseInMemoryDatabase("billing-desk-" + Guid.NewGuid()).Options;
        await using var citizenDb = new CitizenDbContext(citizenOptions);
        await using var deskDb = new MunicipalityDbContext(municipalOptions);
        var protection = new EphemeralDataProtectionProvider();
        var citizen = new CitizenBillingService(citizenDb, protection, new DemoPaymentGateway());
        var desk = new MunicipalBillingService(deskDb, protection);
        citizenDb.Users.Add(new Baladi.CitizenPortal.Models.CitizenUser { Id = "owner", UserName = "owner", FullName = "Test citizen", Email = "owner@example.test" });
        await citizenDb.SaveChangesAsync();
        await citizen.ActivateAsync("owner"); await citizen.ActivateAsync("owner");
        var account = await citizenDb.BillingAccounts.SingleAsync();
        var profileEvent = JsonSerializer.Deserialize<BillingAccountPublished>((await citizenDb.OutboxMessages.SingleAsync()).Payload)!;
        check(await citizenDb.BillingAccounts.CountAsync() == 1 && await citizenDb.OutboxMessages.CountAsync() == 1,
            "Billing activation durably publishes one profile and is idempotent");
        check(await desk.ReceiveAccountAsync(profileEvent) == "Received" && await desk.ReceiveAccountAsync(profileEvent) == "Duplicate",
            "Municipal directory populated through contract; duplicate profile ignored");

        async Task<(Guid Id, TaxChargeChanged Snapshot)> Issue(decimal amount, string currency = "USD")
        {
            var model = new IssueTaxChargeViewModel { BillingAccountId = account.Id, Kind = ChargeKind.Fee,
                Description = "Synthetic municipal fee", Amount = amount, Currency = currency,
                DueAtUtc = DateTime.UtcNow.AddDays(10), SubmissionToken = desk.IssueToken("admin") };
            var id = await desk.IssueAsync(model, "admin");
            check(await desk.IssueAsync(model, "admin") == id, "Replayed issue form returns same charge");
            var snapshot = JsonSerializer.Deserialize<TaxChargeChanged>((await deskDb.OutboxMessages
                .SingleAsync(x => x.MessageType == nameof(TaxChargeChanged) && x.Payload.Contains(id.ToString()))).Payload)!;
            await citizen.ReceiveChargeAsync(snapshot);
            return (id, snapshot);
        }
        async Task<TaxPaymentSubmitted> Submit(Guid id, SimulationOutcome simulation)
        {
            var form = new PayTaxViewModel { PaymentToken = citizen.PaymentToken("owner", id), Simulation = simulation };
            await citizen.PayAsync("owner", id, form);
            var attempt = await citizenDb.TaxPayments.Where(x => x.ChargeId == id && x.Outcome == PaymentOutcome.Pending).SingleAsync();
            return JsonSerializer.Deserialize<TaxPaymentSubmitted>((await citizenDb.OutboxMessages.SingleAsync(x => x.MessageId == attempt.Id)).Payload)!;
        }
        async Task<TaxChargeChanged> Confirm(TaxPaymentSubmitted m)
        {
            await desk.ReceivePaymentAsync(m);
            return JsonSerializer.Deserialize<TaxChargeChanged>((await deskDb.OutboxMessages.SingleAsync(x => x.MessageId == m.PaymentId)).Payload)!;
        }
        var first = await Issue(25.50m);
        check(await citizen.ReceiveChargeAsync(first.Snapshot) == "Duplicate" && await citizenDb.TaxCharges.CountAsync() == 1,
            "Duplicate charge delivery does not double the balance");
        check(await citizen.OwnChargeAsync("other", first.Id) is null, "Citizen cannot read another account's charge");
        await Reject(() => citizen.PayAsync("owner", first.Id, new PayTaxViewModel { PaymentToken = "tampered" }),
            "Tampered payment token rejected");
        var form = new PayTaxViewModel { PaymentToken = citizen.PaymentToken("owner", first.Id), Simulation = SimulationOutcome.Approved };
        await citizen.PayAsync("owner", first.Id, form); await citizen.PayAsync("owner", first.Id, form);
        var pending = await citizenDb.TaxPayments.SingleAsync();
        var payment = JsonSerializer.Deserialize<TaxPaymentSubmitted>((await citizenDb.OutboxMessages.SingleAsync(x => x.MessageId == pending.Id)).Payload)!;
        check(await citizenDb.TaxPayments.CountAsync() == 1 && (await citizen.OwnChargeAsync("owner", first.Id))!.Status == ChargeStatus.Unpaid,
            "Double submit creates one attempt and waits for municipal confirmation");
        await Reject(() => citizen.PayAsync("owner", first.Id, new PayTaxViewModel { PaymentToken = citizen.PaymentToken("owner", first.Id) }),
            "Second payment blocked while confirmation pending");
        var paid = await Confirm(payment);
        check(paid.Outcome == PaymentOutcome.Accepted && paid.Status == ChargeStatus.Paid, "Municipality confirms simulated payment");
        check(await desk.ReceivePaymentAsync(payment) == "Duplicate", "Payment redelivery cannot collect twice");
        await citizen.ReceiveChargeAsync(paid);
        check((await citizen.OwnChargeAsync("owner", first.Id)) is { Status: ChargeStatus.Paid, PendingPaymentId: null }
            && (await citizenDb.TaxPayments.SingleAsync()).Outcome == PaymentOutcome.Accepted,
            "Confirmed payment clears pending state and creates demo receipt");
        await citizen.ReceiveChargeAsync(first.Snapshot with { MessageId = Guid.NewGuid() });
        check((await citizen.OwnChargeAsync("owner", first.Id))!.Status == ChargeStatus.Paid,
            "Late unpaid snapshot cannot regress a paid charge");
        await Reject(() => desk.VoidAsync(first.Id, new VoidTaxChargeViewModel { ExpectedVersion = 2, Reason = "Test" }, "admin"),
            "Paid charge cannot be voided");
        var duplicateAttempt = payment with { MessageId = Guid.NewGuid(), PaymentId = Guid.NewGuid() };
        var duplicateResult = await Confirm(duplicateAttempt);
        check(duplicateResult.Outcome == PaymentOutcome.Rejected && await deskDb.TaxPayments.CountAsync(x => x.Outcome == PaymentOutcome.Accepted) == 1,
            "Another successful simulation cannot pay an already-paid charge");

        var second = await Issue(125000.50m, "LBP");
        var declinedAttempt = await Submit(second.Id, SimulationOutcome.Declined);
        var decline = await Confirm(declinedAttempt); await citizen.ReceiveChargeAsync(decline);
        check(decline.Outcome == PaymentOutcome.Declined && (await citizen.OwnChargeAsync("owner", second.Id)) is { Status: ChargeStatus.Unpaid, PendingPaymentId: null },
            "Declined simulation leaves balance unpaid and allows retry");
        var retry = await Submit(second.Id, SimulationOutcome.Approved);
        await citizen.ReceiveChargeAsync(await Confirm(retry));
        check((await citizen.OwnChargeAsync("owner", second.Id)) is { Status: ChargeStatus.Paid, Currency: "LBP" },
            "Retry after decline succeeds without currency conversion");

        var third = await Issue(10m);
        var racingPayment = await Submit(third.Id, SimulationOutcome.Approved);
        await desk.VoidAsync(third.Id, new VoidTaxChargeViewModel { ExpectedVersion = 1, Reason = "Synthetic correction" }, "admin");
        var voided = JsonSerializer.Deserialize<TaxChargeChanged>((await deskDb.OutboxMessages
            .Where(x => x.Payload.Contains(third.Id.ToString())).ToListAsync()).Select(x => x.Payload)
            .Single(x => JsonSerializer.Deserialize<TaxChargeChanged>(x)!.Status == ChargeStatus.Voided))!;
        await citizen.ReceiveChargeAsync(voided);
        var rejection = await Confirm(racingPayment); await citizen.ReceiveChargeAsync(rejection);
        check((await citizen.OwnChargeAsync("owner", third.Id)) is { Status: ChargeStatus.Voided, PendingPaymentId: null }
            && rejection.Outcome == PaymentOutcome.Rejected,
            "Payment racing a void is rejected and citizen pending flag cleared");
        await Reject(() => desk.ReceivePaymentAsync(racingPayment with { MessageId = Guid.NewGuid(), PaymentId = Guid.NewGuid(), Amount = 999 }),
            "Altered payment amount rejected server-side");
        await Reject(() => desk.IssueAsync(new IssueTaxChargeViewModel { BillingAccountId = account.Id, Amount = 1.001m,
            Description = "Test", Currency = "USD", SubmissionToken = desk.IssueToken("admin"), DueAtUtc = DateTime.UtcNow.AddDays(1) }, "admin"),
            "Fractions smaller than a cent rejected");

        var fourth = await Issue(5m);
        await using var otherDb = new CitizenDbContext(citizenOptions);
        await otherDb.TaxCharges.SingleAsync(x => x.Id == fourth.Id); // In-flight request reads original local revision.
        var otherService = new CitizenBillingService(otherDb, protection, new DemoPaymentGateway());
        await Submit(fourth.Id, SimulationOutcome.Approved);
        try
        {
            await otherService.PayAsync("owner", fourth.Id, new PayTaxViewModel { PaymentToken = otherService.PaymentToken("owner", fourth.Id) });
            throw new Exception("Expected payment concurrency failure");
        }
        catch (DbUpdateConcurrencyException) { check(true, "Local concurrency token blocks two racing payment submissions"); }

        var fifth = await Issue(11m);
        var inFlight = await Submit(fifth.Id, SimulationOutcome.Approved);
        await using var racingDeskDb = new MunicipalityDbContext(municipalOptions);
        await racingDeskDb.TaxCharges.SingleAsync(x => x.Id == fifth.Id);
        var racingDesk = new MunicipalBillingService(racingDeskDb, protection);
        await desk.VoidAsync(fifth.Id, new VoidTaxChargeViewModel { ExpectedVersion = 1, Reason = "Concurrent correction" }, "admin");
        try
        {
            await racingDesk.ReceivePaymentAsync(inFlight);
            throw new Exception("Expected municipal payment/void concurrency failure");
        }
        catch (DbUpdateConcurrencyException) { check(true, "Municipal concurrency token prevents stale payment from overwriting a void"); }

        var municipalServices = new ServiceCollection().AddSingleton(desk).BuildServiceProvider();
        using var municipalConsumer = new Baladi.MunicipalityDesk.Messaging.FinanceConsumer(null!, null!,
            Options.Create(new Baladi.MunicipalityDesk.Messaging.RabbitMqOptions()), municipalServices.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<Baladi.MunicipalityDesk.Messaging.FinanceConsumer>.Instance);
        check(await municipalConsumer.DispatchMessageAsync(JsonSerializer.SerializeToUtf8Bytes(profileEvent), FinanceRoutes.Account,
            new BasicProperties { Type = nameof(BillingAccountPublished), CorrelationId = account.Id.ToString() }, municipalServices) == "Duplicate",
            "Dedicated municipal finance consumer routes billing profiles");
        var citizenServices = new ServiceCollection().AddSingleton(citizen).BuildServiceProvider();
        using var citizenConsumer = new Baladi.CitizenPortal.Messaging.FinanceConsumer(null!, null!,
            Options.Create(new Baladi.CitizenPortal.Messaging.RabbitMqOptions()), citizenServices.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<Baladi.CitizenPortal.Messaging.FinanceConsumer>.Instance);
        check(await citizenConsumer.DispatchMessageAsync(JsonSerializer.SerializeToUtf8Bytes(paid), FinanceRoutes.Charge,
            new BasicProperties { Type = nameof(TaxChargeChanged), CorrelationId = first.Id.ToString() }, citizenServices) == "Duplicate",
            "Dedicated citizen finance consumer routes charge snapshots");
        await Reject(() => citizenConsumer.DispatchMessageAsync(JsonSerializer.SerializeToUtf8Bytes(paid), FinanceRoutes.Charge,
            new BasicProperties { Type = nameof(TaxChargeChanged), CorrelationId = Guid.NewGuid().ToString() }, citizenServices),
            "Finance consumer rejects mismatched aggregate envelope");
    }
}
