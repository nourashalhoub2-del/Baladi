using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Baladi.MunicipalityDesk.Messaging;
using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
using Baladi.CitizenPortal.Services;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Repositories;
using Baladi.MunicipalityDesk.Services;
using NoOpStaffRealtimeNotifier = Baladi.MunicipalityDesk.Services.NoOpStaffRealtimeNotifier;
using Baladi.SharedContracts.Enums;
using Baladi.SharedContracts.Messages;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

var passed = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new Exception("FAIL: " + name);
    Console.WriteLine("PASS: " + name);
    passed++;
}

Check(ReportCitizenRules.CanEdit(ReportStatus.Submitted), "Submitted report editable");
Check(!ReportCitizenRules.CanEdit(ReportStatus.UnderReview), "Under review not editable");
Check(!ReportCitizenRules.CanEdit(ReportStatus.Cancelled), "Cancelled not editable");
Check(ReportCitizenRules.CanCancel(ReportStatus.Submitted), "Submitted report cancelable");
Check(!ReportCitizenRules.CanCancel(ReportStatus.InProgress), "In progress not cancelable");

await using var context = new MunicipalityDbContext(new DbContextOptionsBuilder<MunicipalityDbContext>()
    .UseInMemoryDatabase("phase21-case-service")
    .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
    .Options);
var caseRepo = new Phase21CaseRepository();
var caseService = new CaseService(
    caseRepo,
    context,
    Options.Create(new Baladi.MunicipalityDesk.Messaging.RabbitMqOptions
    {
        ReportCreatedRoutingKey = "report.created",
        ReportDetailsChangedRoutingKey = "report.details.changed",
        ReportCancelledRoutingKey = "report.cancelled",
        CaseStatusChangedRoutingKey = "case.status.changed"
    }),
    new CaseHistoryService(new CaseHistoryRepository(context)),
    new NoOpStaffRealtimeNotifier(),
    NullLogger<CaseService>.Instance);

var reportId = caseRepo.Row.ReportId;
var details = new ReportDetailsChanged
{
    MessageId = Guid.NewGuid(),
    ReportId = reportId,
    CaseNumber = caseRepo.Row.CaseNumber,
    Category = "Pothole",
    Description = "Updated description",
    Location = "New location",
    Version = 1,
    UpdatedAtUtc = DateTimeOffset.UtcNow
};
Check(await caseService.ApplyReportDetailsChangedAsync(details) == "Applied", "Details change applied");
Check(caseRepo.Row.Category == "Pothole" && caseRepo.Row.Version == 1, "Case fields updated");

var cancel = new ReportCancelled
{
    MessageId = Guid.NewGuid(),
    ReportId = reportId,
    CaseNumber = caseRepo.Row.CaseNumber,
    Version = 2,
    UpdatedAtUtc = DateTimeOffset.UtcNow
};
caseRepo.Row.Status = ReportStatus.Submitted;
caseRepo.Row.Version = 1;
Check(await caseService.ApplyReportCancelledAsync(cancel) == "Applied", "Cancellation applied");
Check(caseRepo.Row.Status == ReportStatus.Cancelled && caseRepo.Row.Version == 2, "Case cancelled");
Check(await caseService.ApplyReportCancelledAsync(cancel) == "Duplicate", "Duplicate cancel ignored");

// Creation replay after edits must not compare mutable content with the original payload.
Check(!await caseService.CreateFromReportAsync(new ReportCreated
{
    MessageId = Guid.NewGuid(), ReportId = reportId, CaseNumber = caseRepo.Row.CaseNumber,
    Category = "Other", Description = "Original", Location = "Original",
    CreatedAtUtc = caseRepo.Row.CreatedAtUtc
}), "Creation redelivery after editing preserves existing case");

// Simultaneous staff/citizen actions: the municipal state wins, with a response snapshot.
caseRepo.Row.Status = ReportStatus.UnderReview;
caseRepo.Row.Version = 3;
var stale = new ReportDetailsChanged
{
    MessageId = Guid.NewGuid(), ReportId = reportId, CaseNumber = caseRepo.Row.CaseNumber,
    Category = "Noise Complaint", Description = "Stale edit", Location = "Stale location",
    Version = 3, UpdatedAtUtc = DateTimeOffset.UtcNow
};
Check(await caseService.ApplyReportDetailsChangedAsync(stale) == "Rejected", "Concurrent citizen edit rejected explicitly");
Check(caseRepo.Row.Status == ReportStatus.UnderReview && caseRepo.Row.Version == 4,
    "Rejected request preserves staff decision and advances municipal revision");
var response = JsonSerializer.Deserialize<CaseStatusChanged>(
    (await context.OutboxMessages.SingleAsync(x => x.MessageId == stale.MessageId)).Payload)!;
Check(response.Category == "Pothole" && response.Status == ReportStatus.UnderReview && response.Version == 4,
    "Conflict response contains authoritative content and status");
var before = await context.OutboxMessages.CountAsync();
Check(await caseService.ApplyReportDetailsChangedAsync(stale) == "Duplicate"
    && caseRepo.Row.Version == 4 && await context.OutboxMessages.CountAsync() == before,
    "Redelivery does not reapply a rejected request or generate another event");

// A future request is explicitly rejected, not silently acknowledged as outdated.
var future = new ReportCancelled
{
    MessageId = Guid.NewGuid(), ReportId = reportId, CaseNumber = caseRepo.Row.CaseNumber,
    Version = 99, UpdatedAtUtc = DateTimeOffset.UtcNow
};
Check(await caseService.ApplyReportCancelledAsync(future) == "Rejected", "Out-of-order request returns a decision");
Check(caseRepo.Row.Version == 5 && caseRepo.Row.Status == ReportStatus.UnderReview,
    "Out-of-order cancellation cannot overwrite processing status");

// All routing keys are dispatched by the single registered municipal consumer.
var options = Options.Create(new RabbitMqOptions
{
    ReportCreatedRoutingKey = "report.created", ReportDetailsChangedRoutingKey = "report.details.changed",
    ReportCancelledRoutingKey = "report.cancelled"
});
var services = new ServiceCollection().AddSingleton<ICaseService>(caseService).BuildServiceProvider();
using var dispatcher = new MunicipalityEventsConsumer(null!, null!, options, services.GetRequiredService<IServiceScopeFactory>(),
    NullLogger<MunicipalityEventsConsumer>.Instance);
Check(await dispatcher.DispatchMessageAsync(JsonSerializer.SerializeToUtf8Bytes(stale),
    options.Value.ReportDetailsChangedRoutingKey, new BasicProperties { Type = nameof(ReportDetailsChanged) }, services) == "Duplicate",
    "Dispatcher routes edits to edit handler");
Check(await dispatcher.DispatchMessageAsync(JsonSerializer.SerializeToUtf8Bytes(cancel),
    options.Value.ReportCancelledRoutingKey, new BasicProperties { Type = nameof(ReportCancelled) }, services) == "Duplicate",
    "Dispatcher routes cancellations to cancellation handler");
Check(await dispatcher.DispatchMessageAsync(JsonSerializer.SerializeToUtf8Bytes(new ReportCreated
{
    MessageId = Guid.NewGuid(), ReportId = reportId, CaseNumber = caseRepo.Row.CaseNumber,
    Category = "Other", Description = "Original", Location = "Original", CreatedAtUtc = caseRepo.Row.CreatedAtUtc
}), options.Value.ReportCreatedRoutingKey, new BasicProperties { Type = nameof(ReportCreated) }, services) == "Duplicate",
    "Dispatcher routes creation to creation handler");

try
{
    await dispatcher.DispatchMessageAsync(JsonSerializer.SerializeToUtf8Bytes(stale),
        options.Value.ReportDetailsChangedRoutingKey, new BasicProperties { Type = nameof(ReportCancelled) }, services);
    Check(false, "Mismatched envelope rejected");
}
catch (ValidationException) { Check(true, "Mismatched envelope rejected"); }

await CitizenSynchronizationChecks.Run(Check);
await CaseManagementChecks.Run(Check);
await RazorChecks.Run(Check);
await BillingChecks.Run(Check);

await PermitChecks.Run(Check);
var topologyChannel = System.Reflection.DispatchProxy.Create<IChannel, TopologyChannelDouble>();
var topology = (TopologyChannelDouble)(object)topologyChannel;
await RabbitMqReliabilityTopology.DeclareAsync(topologyChannel, new RabbitMqOptions
{
    ExchangeName = "events", MunicipalityQueue = "municipality.queue", CitizenQueue = "citizen.queue",
    ReportCreatedRoutingKey = "created", ReportDetailsChangedRoutingKey = "edited",
    ReportCancelledRoutingKey = "cancelled", CaseStatusChangedRoutingKey = "status"
}, default);
Check(topology.RetryDeclarations.Count == 14
    && topology.RetryDeclarations.All(x => !x.ContainsKey("x-dead-letter-routing-key")),
    "Per-routing-key retry queues preserve the routing key for every message type");
Check(topology.RetryDeclarations.All(x => (string)x["x-dead-letter-exchange"]! == "events"),
    "Retries return to original business exchange");

Console.WriteLine($"PASS: {passed} Phase 2.1 checks (in-memory service verification, no live broker/SQL).");

sealed class Phase21CaseRepository : ICaseRepository
{
    public Baladi.MunicipalityDesk.Models.MunicipalCase Row { get; set; } = new()
    {
        ReportId = Guid.NewGuid(),
        CaseNumber = "BAL-PHASE21",
        Category = "Other",
        Department = "General Services",
        Description = "Original",
        Location = "Original",
        Status = ReportStatus.Submitted,
        Version = 0,
        CreatedAtUtc = DateTimeOffset.UtcNow.AddHours(-2)
    };

    public Task<Baladi.MunicipalityDesk.Models.MunicipalCase?> GetByReportIdAsync(Guid id, CancellationToken ct = default)
        => Task.FromResult<Baladi.MunicipalityDesk.Models.MunicipalCase?>(id == Row.ReportId ? Copy() : null);

    public Task<bool> TryApplyCitizenDetailsAsync(Guid id, long version, string category, string description,
        string location, long newVersion, DateTimeOffset time, CancellationToken ct = default)
    {
        if (id != Row.ReportId || Row.Version != version || Row.Status != ReportStatus.Submitted) return Task.FromResult(false);
        Row.Category = category;
        Row.Description = description;
        Row.Location = location;
        Row.Version = newVersion;
        Row.UpdatedAtUtc = time;
        return Task.FromResult(true);
    }

    public Task<bool> TryApplyCitizenCancellationAsync(Guid id, long version, long newVersion, DateTimeOffset time,
        CancellationToken ct = default)
    {
        if (id != Row.ReportId || Row.Version != version || Row.Status != ReportStatus.Submitted) return Task.FromResult(false);
        Row.Status = ReportStatus.Cancelled;
        Row.Version = newVersion;
        Row.UpdatedAtUtc = time;
        return Task.FromResult(true);
    }

    private Baladi.MunicipalityDesk.Models.MunicipalCase Copy() => new()
    {
        ReportId = Row.ReportId,
        CaseNumber = Row.CaseNumber,
        Category = Row.Category,
        Department = Row.Department,
        Description = Row.Description,
        Location = Row.Location,
        Status = Row.Status,
        Version = Row.Version,
        CreatedAtUtc = Row.CreatedAtUtc,
        UpdatedAtUtc = Row.UpdatedAtUtc
    };

    public Task<List<Baladi.MunicipalityDesk.Models.MunicipalCase>> GetAllAsync(CancellationToken ct = default) =>
        throw new NotSupportedException();
    public Task AddAsync(Baladi.MunicipalityDesk.Models.MunicipalCase item, CancellationToken ct = default) =>
        throw new NotSupportedException();
    public Task UpdateAsync(Baladi.MunicipalityDesk.Models.MunicipalCase item, CancellationToken ct = default) =>
        throw new NotSupportedException();
    public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(1);
    public Task<bool> TryUpdateStatusAsync(Guid id, long version, ReportStatus status, DateTimeOffset time,
        CancellationToken ct = default)
    {
        if (id != Row.ReportId || Row.Version != version) return Task.FromResult(false);
        Row.Status = status;
        Row.Version++;
        Row.UpdatedAtUtc = time;
        return Task.FromResult(true);
    }
}