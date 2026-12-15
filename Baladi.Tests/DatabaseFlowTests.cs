using System.Text.Json;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Messaging;
using CitizenRabbit = Baladi.CitizenPortal.Messaging.RabbitMqOptions;
using Baladi.CitizenPortal.Models;
using Baladi.CitizenPortal.Services;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Messaging;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Services;
using Baladi.SharedContracts;
using Baladi.SharedContracts.Messages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Baladi.Tests;

public sealed class DatabaseFlowTests
{
    [Fact]
    public async Task Concurrent_bookings_allow_only_one_confirmation_for_capacity_one()
    {
        await using var db = await DeskAsync();
        if (db is null) throw new InvalidOperationException("SQL Server was not reachable, so this test did not run.");
        var officeId = Guid.NewGuid();
        var day = NextMonday();
        var start = LebanonTime.ToUtc(day, new TimeOnly(8, 0));
        db.Offices.Add(new MunicipalOffice { OfficeId = officeId, NameEn = "Test office", NameAr = "مكتب", NameFr = "Bureau", IsActive = true });
        db.OfficeHours.Add(new MunicipalOfficeHour
        {
            HourId = Guid.NewGuid(), OfficeId = officeId, DayOfWeek = (int)day.DayOfWeek,
            Opens = "08:00", Closes = "08:30", SlotMinutes = 30, Capacity = 1
        });
        await db.SaveChangesAsync();

        try
        {
            var firstId = Guid.NewGuid();
            var secondId = Guid.NewGuid();
            async Task Apply(Guid id)
            {
                await using var context = NewDesk();
                var service = new DeskOperationsService(context, Options.Create(DeskOptions()), new NoOpStaffRealtimeNotifier());
                await service.ApplyAsync(Operation(id, officeId, start, "book", 1), CancellationToken.None);
            }

            await Task.WhenAll(Apply(firstId), Apply(secondId));
            var rows = await db.Appointments.AsNoTracking().Where(item => item.AppointmentId == firstId || item.AppointmentId == secondId).ToListAsync();
            Assert.Equal(2, rows.Count);
            Assert.Equal(1, rows.Count(item => item.Status == "Confirmed"));
            Assert.Equal(1, rows.Count(item => item.Status == "Rejected"));

            var confirmed = rows.Single(item => item.Status == "Confirmed");
            await using (var context = NewDesk())
            {
                var service = new DeskOperationsService(context, Options.Create(DeskOptions()), new NoOpStaffRealtimeNotifier());
                await service.ApplyAsync(Operation(confirmed.AppointmentId, officeId, start, "cancel", 2), CancellationToken.None);
            }

            var thirdId = Guid.NewGuid();
            await using (var context = NewDesk())
            {
                var service = new DeskOperationsService(context, Options.Create(DeskOptions()), new NoOpStaffRealtimeNotifier());
                await service.ApplyAsync(Operation(thirdId, officeId, start, "book", 1), CancellationToken.None);
            }

            var reopened = await db.Appointments.AsNoTracking().SingleAsync(item => item.AppointmentId == thirdId);
            Assert.Equal("Confirmed", reopened.Status);
            var cancelled = await db.Appointments.AsNoTracking().SingleAsync(item => item.AppointmentId == confirmed.AppointmentId);
            Assert.Equal("Cancelled", cancelled.Status);
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("DELETE FROM MunicipalAppointments WHERE OfficeId = {0}", officeId);
            await db.Database.ExecuteSqlRawAsync("DELETE FROM MunicipalOfficeHours WHERE OfficeId = {0}", officeId);
            await db.Database.ExecuteSqlRawAsync("DELETE FROM MunicipalOffices WHERE OfficeId = {0}", officeId);
        }
    }

    [Fact]
    public async Task Reschedule_keeps_the_original_slot_when_the_new_one_is_full()
    {
        await using var db = await DeskAsync();
        if (db is null) throw new InvalidOperationException("SQL Server was not reachable, so this test did not run.");
        var officeId = Guid.NewGuid();
        var day = NextMonday();
        var first = LebanonTime.ToUtc(day, new TimeOnly(8, 0));
        var second = LebanonTime.ToUtc(day, new TimeOnly(8, 30));
        db.Offices.Add(new MunicipalOffice { OfficeId = officeId, NameEn = "Test office", NameAr = "مكتب", NameFr = "Bureau", IsActive = true });
        db.OfficeHours.Add(new MunicipalOfficeHour
        {
            HourId = Guid.NewGuid(), OfficeId = officeId, DayOfWeek = (int)day.DayOfWeek,
            Opens = "08:00", Closes = "09:00", SlotMinutes = 30, Capacity = 1
        });
        await db.SaveChangesAsync();
        var kept = Guid.NewGuid();
        var occupant = Guid.NewGuid();
        try
        {
            await using (var context = NewDesk())
            {
                var service = new DeskOperationsService(context, Options.Create(DeskOptions()), new NoOpStaffRealtimeNotifier());
                await service.ApplyAsync(Operation(kept, officeId, first, "book", 1), CancellationToken.None);
                await service.ApplyAsync(Operation(occupant, officeId, second, "book", 1), CancellationToken.None);
                await service.ApplyAsync(Operation(kept, officeId, second, "reschedule", 2), CancellationToken.None);
            }

            var original = await db.Appointments.AsNoTracking().SingleAsync(item => item.AppointmentId == kept);
            Assert.Equal("Confirmed", original.Status);
            Assert.Equal(first, original.StartsAtUtc);
            await using (var context = NewDesk())
            {
                var service = new DeskOperationsService(context, Options.Create(DeskOptions()), new NoOpStaffRealtimeNotifier());
                await service.ApplyAsync(Operation(occupant, officeId, second, "cancel", 2), CancellationToken.None);
                await service.ApplyAsync(Operation(kept, officeId, second, "reschedule", 3), CancellationToken.None);
            }

            var moved = await db.Appointments.AsNoTracking().SingleAsync(item => item.AppointmentId == kept);
            Assert.Equal("Confirmed", moved.Status);
            Assert.Equal(second, moved.StartsAtUtc);
            var replacement = Guid.NewGuid();
            await using (var context = NewDesk())
            {
                var service = new DeskOperationsService(context, Options.Create(DeskOptions()), new NoOpStaffRealtimeNotifier());
                await service.ApplyAsync(Operation(replacement, officeId, first, "book", 1), CancellationToken.None);
            }

            var freed = await db.Appointments.AsNoTracking().SingleAsync(item => item.AppointmentId == replacement);
            Assert.Equal("Confirmed", freed.Status);
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("DELETE FROM MunicipalAppointments WHERE OfficeId = {0}", officeId);
            await db.Database.ExecuteSqlRawAsync("DELETE FROM OutboxMessages WHERE Payload LIKE {0}", "%" + officeId + "%");
            await db.Database.ExecuteSqlRawAsync("DELETE FROM MunicipalOfficeHours WHERE OfficeId = {0}", officeId);
            await db.Database.ExecuteSqlRawAsync("DELETE FROM MunicipalOffices WHERE OfficeId = {0}", officeId);
        }
    }

    [Fact]
    public async Task Duplicate_payment_events_do_not_duplicate_revenue()
    {
        await using var db = await DeskAsync();
        if (db is null) throw new InvalidOperationException("SQL Server was not reachable, so this test did not run.");
        var paymentId = Guid.NewGuid();
        var service = new DeskOperationsService(db, Options.Create(DeskOptions()), new NoOpStaffRealtimeNotifier());
        var first = Event(paymentId, "Paid", 1, 25m);
        await service.ApplyPaymentEventAsync(first, CancellationToken.None);
        await service.ApplyPaymentEventAsync(Event(paymentId, "Paid", 1, 25m), CancellationToken.None);
        var rows = await db.Payments.AsNoTracking().Where(item => item.PaymentId == paymentId).ToListAsync();
        Assert.Single(rows);
        Assert.Equal(25m, rows[0].Amount);
        await service.ApplyPaymentEventAsync(Event(paymentId, "Declined", 2, 25m), CancellationToken.None);
        rows = await db.Payments.AsNoTracking().Where(item => item.PaymentId == paymentId).ToListAsync();
        Assert.Single(rows);
        Assert.Equal("Declined", rows[0].Status);
        Assert.Equal(0, await db.Payments.CountAsync(item => item.PaymentId == paymentId && item.Status == "Paid"));
        await db.Database.ExecuteSqlRawAsync("DELETE FROM MunicipalPayments WHERE PaymentId = {0}", paymentId);
    }

    [Fact]
    public async Task Sandbox_checkout_records_success_decline_and_cancel_without_trusting_the_browser()
    {
        await using var db = await CitizenAsync();
        if (db is null) throw new InvalidOperationException("SQL Server was not reachable, so this test did not run.");
        var serviceId = Guid.NewGuid();
        db.PublicServices.Add(new PublicServiceItem
        {
            ServiceId = serviceId, NameEn = "Test fee", NameAr = "رسم", NameFr = "Frais",
            SummaryEn = "test", SummaryAr = "test", SummaryFr = "test",
            IsActive = true, FeeAmount = 12.50m, FeeCurrency = "USD", SortOrder = 900
        });
        await db.SaveChangesAsync();
        var payments = new SandboxPaymentService(db, Options.Create(CitizenOptions()));
        var citizen = "test-citizen";
        try
        {
            var success = await payments.IssueServiceInvoiceAsync(serviceId, citizen, CancellationToken.None);
            success = await payments.ApplySandboxActionAsync(success.PaymentId, citizen, "simulate-success", CancellationToken.None);
            Assert.Equal("Paid", success.Status);
            Assert.StartsWith("SANDBOX-", success.ProviderReference);
            var declined = await payments.IssueServiceInvoiceAsync(serviceId, citizen, CancellationToken.None);
            declined = await payments.ApplySandboxActionAsync(declined.PaymentId, citizen, "simulate-decline", CancellationToken.None);
            Assert.Equal("Declined", declined.Status);
            var cancelled = await payments.IssueServiceInvoiceAsync(serviceId, citizen, CancellationToken.None);
            cancelled = await payments.ApplySandboxActionAsync(cancelled.PaymentId, citizen, "simulate-cancel", CancellationToken.None);
            Assert.Equal("Cancelled", cancelled.Status);
            var events = await db.OutboxMessages.AsNoTracking().Where(item => item.MessageType == nameof(PaymentEvent) && item.Payload.Contains(citizen)).ToListAsync();
            Assert.Contains(events, item => item.Payload.Contains(PaymentEventNames.PaymentSucceeded));
            Assert.Contains(events, item => item.Payload.Contains(PaymentEventNames.PaymentFailed));
            Assert.Contains(events, item => item.Payload.Contains(PaymentEventNames.PaymentCancelled));
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("DELETE FROM OutboxMessages WHERE Payload LIKE {0}", "%" + citizen + "%");
            await db.Database.ExecuteSqlRawAsync("DELETE FROM ServicePayments WHERE CitizenUserId = {0}", citizen);
            await db.Database.ExecuteSqlRawAsync("DELETE FROM PublicServices WHERE ServiceId = {0}", serviceId);
        }
    }

    private static CivicOperation Operation(Guid id, Guid officeId, DateTimeOffset start, string action, long version) => new()
    {
        MessageId = Guid.NewGuid(),
        ReportId = id,
        Kind = CivicOperationKinds.AppointmentRequest,
        Version = version,
        UpdatedAtUtc = DateTimeOffset.UtcNow,
        Payload = JsonSerializer.Serialize(new AppointmentRequestPayload
        {
            AppointmentId = id,
            Reference = "APT-" + id.ToString("N")[..8],
            CitizenUserId = "test",
            ServiceId = Guid.NewGuid(),
            ServiceName = "Test",
            OfficeId = officeId,
            StartsAtUtc = start,
            EndsAtUtc = start.AddMinutes(30),
            Action = action,
            Version = version
        })
    };

    private static PaymentEvent Event(Guid id, string status, long version, decimal amount) => new()
    {
        MessageId = Guid.NewGuid(),
        ReportId = id,
        EventName = PaymentEvent.NameForStatus(status),
        ContractVersion = PaymentEvent.CurrentContractVersion,
        Version = version,
        Category = PaymentCategories.MunicipalFee,
        ProviderMode = PaymentProviderModes.Sandbox,
        ProviderName = "Sandbox",
        InvoiceNumber = "INV-TEST",
        CitizenUserId = "test",
        ServiceName = "Test",
        Description = "Test",
        Amount = amount,
        Currency = "USD",
        Status = status,
        OccurredAtUtc = DateTimeOffset.UtcNow
    };

    private static async Task<MunicipalityDbContext?> DeskAsync()
    {
        var db = NewDesk();
        if (!await db.Database.CanConnectAsync()) { await db.DisposeAsync(); return null; }
        await Baladi.MunicipalityDesk.Services.CivicSchema.EnsureAsync(db);
        return db;
    }

    private static MunicipalityDbContext NewDesk()
    {
        var options = new DbContextOptionsBuilder<MunicipalityDbContext>().UseSqlServer(Connection("Baladi.MunicipalityDesk", "MunicipalityConnection")).Options;
        return new MunicipalityDbContext(options);
    }

    private static async Task<CitizenDbContext?> CitizenAsync()
    {
        var options = new DbContextOptionsBuilder<CitizenDbContext>().UseSqlServer(Connection("Baladi.CitizenPortal", "CitizenConnection")).Options;
        var db = new CitizenDbContext(options);
        if (!await db.Database.CanConnectAsync()) { await db.DisposeAsync(); return null; }
        await Baladi.CitizenPortal.Services.CivicSchema.EnsureAsync(db);
        return db;
    }

    private static string Connection(string project, string name)
    {
        var json = File.ReadAllText(Path.Combine(FindRoot(), project, "appsettings.json"));
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("ConnectionStrings").GetProperty(name).GetString()!;
    }

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "Baladi.CitizenPortal"))) dir = dir.Parent;
        return dir?.FullName ?? Directory.GetCurrentDirectory();
    }

    private static Baladi.MunicipalityDesk.Messaging.RabbitMqOptions DeskOptions() => new()
    {
        HostName = "localhost", Port = 5672, UserName = "guest", Password = "guest", VirtualHost = "/",
        ExchangeName = "baladi.events", MunicipalityQueue = "municipality.cases.queue", CitizenQueue = "citizen.updates.queue",
        ReportCreatedRoutingKey = "report.created", CaseStatusChangedRoutingKey = "case.status.changed",
        ReportDetailsChangedRoutingKey = "report.details.changed", ReportCancelledRoutingKey = "report.cancelled"
    };

    private static CitizenRabbit CitizenOptions() => new()
    {
        HostName = "localhost", Port = 5672, UserName = "guest", Password = "guest", VirtualHost = "/",
        ExchangeName = "baladi.events", MunicipalityQueue = "municipality.cases.queue", CitizenQueue = "citizen.updates.queue",
        ReportCreatedRoutingKey = "report.created", CaseStatusChangedRoutingKey = "case.status.changed",
        ReportDetailsChangedRoutingKey = "report.details.changed", ReportCancelledRoutingKey = "report.cancelled"
    };

    private static DateOnly NextMonday()
    {
        var day = DateOnly.FromDateTime(DateTime.Today.AddDays(10));
        while (day.DayOfWeek != DayOfWeek.Monday) day = day.AddDays(1);
        return day;
    }

}
