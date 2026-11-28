using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Baladi.SharedContracts.Enums;
using Baladi.SharedContracts.Messages;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Services;
using Baladi.CitizenPortal.Models;
using Baladi.CitizenPortal.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

var passed = 0;
void Check(bool condition, string description)
{
    if (!condition) throw new Exception("FAIL: " + description);
    passed++;
}
async Task Throws<T>(Func<Task> action, string description) where T : Exception
{
    try { await action(); }
    catch (T) { passed++; return; }
    throw new Exception("FAIL: " + description);
}
var legal = new HashSet<(ReportStatus, ReportStatus)>
{
    (ReportStatus.Submitted, ReportStatus.UnderReview), (ReportStatus.Submitted, ReportStatus.Rejected),
    (ReportStatus.UnderReview, ReportStatus.Assigned), (ReportStatus.UnderReview, ReportStatus.Rejected),
    (ReportStatus.Assigned, ReportStatus.InProgress), (ReportStatus.InProgress, ReportStatus.Resolved),
    (ReportStatus.Resolved, ReportStatus.Closed)
};
foreach (var from in Enum.GetValues<ReportStatus>())
foreach (var to in Enum.GetValues<ReportStatus>())
{
    var repo = new CaseRepo { Row = CaseRepo.NewCase(from) };
    await using var context = new VerificationDbContext(repo);
    var service = MakeCaseService(repo, context);
    Check(service.GetAllowedNextStatuses(from).Contains(to) == legal.Contains((from, to)), "Allowed dropdown transition");
    if (legal.Contains((from, to)))
    {
        var result = await service.UpdateStatusAsync(repo.Row.ReportId, to, 0);
        Check(result.MessageId != Guid.Empty && repo.Row.Status == to && repo.Row.Version == 1, "Legal transition committed");
        var outbox = context.CommittedMessages.Single();
        var message = JsonSerializer.Deserialize<CaseStatusChanged>(outbox.Payload)!;
        Check(message.ReportId == repo.Row.ReportId && message.CaseNumber == repo.Row.CaseNumber
            && message.Version == 1 && message.Status == to && message.MessageId != Guid.Empty
            && message.UpdatedAtUtc == repo.Row.UpdatedAtUtc, "Outbox payload matches saved state");
        Check(outbox.MessageId == result.MessageId && message.MessageId == result.MessageId
            && outbox.MessageType == nameof(CaseStatusChanged) && outbox.RoutingKey == "case.status.changed",
            "Outbox identity, type and routing key match result");
        Check(outbox.PublishedAtUtc is null && outbox.Attempts == 0 && outbox.NextAttemptAtUtc is null
            && outbox.LastError is null && outbox.CreatedAtUtc == message.UpdatedAtUtc,
            "Successful local operation leaves an unpublished outbox event");
        Check(context.TransactionsBegun == 1 && context.TransactionsCommitted == 1
            && context.SaveCalls == 1 && context.SavedInsideTransaction,
            "Service saves the event inside the status transaction and commits once");
    }
    else
    {
        await Throws<ValidationException>(() => service.UpdateStatusAsync(repo.Row.ReportId, to, 0), "Illegal/no-op/terminal transition");
        Check(repo.Row.Version == 0 && context.CommittedMessages.Count == 0
            && context.TransactionsBegun == 0 && !context.ChangeTracker.HasChanges(),
            "Rejected change stages no transaction, update or event");
    }
}
{
    var repo = new CaseRepo();
    await using var context = new VerificationDbContext(repo);
    var service = MakeCaseService(repo, context);
    await Throws<ValidationException>(() => service.UpdateStatusAsync(repo.Row.ReportId, (ReportStatus)999, 0), "Undefined enum");
    await Throws<ValidationException>(() => service.UpdateStatusAsync(Guid.Empty, ReportStatus.UnderReview, 0), "Empty ID");
    await Throws<ValidationException>(() => service.UpdateStatusAsync(repo.Row.ReportId, ReportStatus.UnderReview, -1), "Negative expected version");
    await Throws<DbUpdateConcurrencyException>(() => service.UpdateStatusAsync(repo.Row.ReportId, ReportStatus.UnderReview, 1), "Stale form");
    await Throws<KeyNotFoundException>(() => service.UpdateStatusAsync(Guid.NewGuid(), ReportStatus.UnderReview, 0), "Missing case");
    repo.LoseRace = true;
    await Throws<DbUpdateConcurrencyException>(() => service.UpdateStatusAsync(repo.Row.ReportId, ReportStatus.UnderReview, 0), "Conditional update lost race");
    Check(context.CommittedMessages.Count == 0 && repo.Row.Version == 0
        && context.TransactionsRolledBack == 1, "Lost race rolls back and creates no event");
    repo.LoseRace = false; repo.FailSave = true;
    await Throws<InvalidOperationException>(() => service.UpdateStatusAsync(repo.Row.ReportId, ReportStatus.UnderReview, 0), "Database failure");
    Check(context.CommittedMessages.Count == 0 && repo.Row.Version == 0, "No event after failed conditional update");
    repo.FailSave = false; context.FailOutboxSave = true;
    await Throws<DbUpdateException>(() => service.UpdateStatusAsync(repo.Row.ReportId, ReportStatus.UnderReview, 0), "Outbox save failure");
    Check(repo.Row.Version == 0 && repo.Row.Status == ReportStatus.Submitted && repo.Row.UpdatedAtUtc is null
        && context.CommittedMessages.Count == 0 && !context.ChangeTracker.HasChanges(),
        "Outbox failure rolls back staged status, version and timestamp");
    context.FailOutboxSave = false; context.FailCommit = true;
    await Throws<InvalidOperationException>(() => service.UpdateStatusAsync(repo.Row.ReportId, ReportStatus.UnderReview, 0), "Commit failure before commit");
    Check(repo.Row.Version == 0 && context.CommittedMessages.Count == 0, "Failed commit retains neither status nor event");
    context.FailCommit = false;
    var result = await service.UpdateStatusAsync(repo.Row.ReportId, ReportStatus.UnderReview, 0);
    Check(result.MessageId != Guid.Empty && repo.Row.Version == 1 && repo.Row.Status == ReportStatus.UnderReview
        && context.CommittedMessages.Single().PublishedAtUtc is null,
        "Retry after failed transaction commits one local update and pending event without a broker");
    Check(context.ActiveTransaction is null, "All success/failure transactions disposed");
}
{
    var repo = new ReportRepo(); var service = new ReportStatusService(repo,
        new Baladi.CitizenPortal.Services.NoOpCitizenRealtimeNotifier());
    var original = (await repo.GetByReportIdAsync(repo.Row.ReportId))!;
    CaseStatusChanged Event(long version, ReportStatus status = ReportStatus.Assigned, DateTimeOffset? at = null,
        Guid? reportId = null, string? caseNumber = null, Guid? messageId = null) => new()
    {
        MessageId = messageId ?? Guid.NewGuid(), ReportId = reportId ?? repo.Row.ReportId,
        CaseNumber = caseNumber ?? repo.Row.CaseNumber, Status = status, Version = version,
        UpdatedAtUtc = at ?? original.CreatedAtUtc.AddMinutes(version)
    };
    var newer = Event(3, ReportStatus.InProgress);
    Check(await service.ApplyAsync(newer), "Skipped intermediate versions accepted");
    Check(!await service.ApplyAsync(newer), "Exact duplicate ignored");
    Check(!await service.ApplyAsync(Event(1, ReportStatus.UnderReview)), "Outdated update ignored");
    Check(repo.Row.Version == 3 && repo.Row.Status == ReportStatus.InProgress && repo.Row.UpdatedAtUtc == newer.UpdatedAtUtc,
        "Duplicate/outdated updates did not overwrite status");
    Check(repo.Row.Description == original.Description && repo.Row.Category == original.Category
        && repo.Row.Location == original.Location && repo.Row.CreatedAtUtc == original.CreatedAtUtc, "Original complaint preserved");
    await Throws<ValidationException>(() => service.ApplyAsync(Event(3, ReportStatus.Resolved)), "Same-version conflicting status");
    await Throws<ValidationException>(() => service.ApplyAsync(Event(3, ReportStatus.InProgress, newer.UpdatedAtUtc.AddSeconds(1))), "Same-version conflicting time");
    await Throws<ValidationException>(() => service.ApplyAsync(Event(4, caseNumber: "WRONG")), "Wrong case number");
    await Throws<KeyNotFoundException>(() => service.ApplyAsync(Event(4, reportId: Guid.NewGuid())), "Unknown report cannot be created");
    await Throws<ValidationException>(() => service.ApplyAsync(Event(4, reportId: Guid.Empty)), "Empty report ID");
    await Throws<ValidationException>(() => service.ApplyAsync(Event(4, messageId: Guid.Empty)), "Empty message ID");
    await Throws<ValidationException>(() => service.ApplyAsync(Event(4, (ReportStatus)999)), "Undefined incoming status");
    await Throws<ValidationException>(() => service.ApplyAsync(Event(4, ReportStatus.Submitted)), "Cannot reset to Submitted");
    await Throws<ValidationException>(() => service.ApplyAsync(Event(0)), "Invalid incoming version");
    await Throws<ValidationException>(() => service.ApplyAsync(Event(4, at: default(DateTimeOffset))), "Missing timestamp");
    await Throws<ValidationException>(() => service.ApplyAsync(Event(4, at: DateTimeOffset.UtcNow.AddHours(1))), "Future timestamp");
    await Throws<ValidationException>(() => service.ApplyAsync(Event(4, at: newer.UpdatedAtUtc.ToOffset(TimeSpan.FromHours(2)))), "Non-UTC timestamp");
    await Throws<ValidationException>(() => service.ApplyAsync(Event(4, at: original.CreatedAtUtc.AddSeconds(-1))), "Before creation");
    await Throws<ValidationException>(() => service.ApplyAsync(Event(4, at: newer.UpdatedAtUtc.AddSeconds(-1))), "New version with backwards time");
    // Simulate a competing scope committing v5 after this service read v3.
    repo.BeforeUpdate = () => { repo.Row.Status = ReportStatus.Closed; repo.Row.Version = 5; repo.Row.UpdatedAtUtc = Event(5).UpdatedAtUtc; };
    Check(!await service.ApplyAsync(Event(4, ReportStatus.Resolved)), "Race re-read identifies stale update");
    Check(repo.Row.Version == 5 && repo.Row.Status == ReportStatus.Closed, "Older racing update cannot overwrite newer state");
    repo.AlwaysLoseRace = true;
    await Throws<DbUpdateConcurrencyException>(() => service.ApplyAsync(Event(6, ReportStatus.Closed)), "Bounded concurrency retries");
}
Console.WriteLine($"PASS: {passed} service checks (all transitions, outbox payloads, simulated transaction failures, validation, duplicate/stale/skipped events).");
Console.WriteLine("SQL transactions are simulated by verification-only fixtures; no SQL connections, RabbitMQ, credentials or existing records are accessed. Live SQL rollback/publication still requires manual verification.");

static CaseService MakeCaseService(CaseRepo repo, VerificationDbContext context) => new(repo, context,
    Options.Create(new Baladi.MunicipalityDesk.Messaging.RabbitMqOptions
    {
        CaseStatusChangedRoutingKey = "case.status.changed"
    }),
    new Baladi.MunicipalityDesk.Services.CaseHistoryService(new NoOpCaseHistoryRepository()),
    new Baladi.MunicipalityDesk.Services.NoOpStaffRealtimeNotifier(),
    NullLogger<CaseService>.Instance);
sealed class NoOpCaseHistoryRepository : Baladi.MunicipalityDesk.Repositories.ICaseHistoryRepository
{
    public Task AddAsync(Baladi.MunicipalityDesk.Models.CaseHistoryEntry entry, CancellationToken ct = default) => Task.CompletedTask;
    public Task<List<Baladi.MunicipalityDesk.Models.CaseHistoryEntry>> GetForReportAsync(Guid reportId, CancellationToken ct = default)
        => Task.FromResult(new List<Baladi.MunicipalityDesk.Models.CaseHistoryEntry>());
    public Task<int> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(0);
}
sealed class CaseRepo : Baladi.MunicipalityDesk.Repositories.ICaseRepository
{
    public MunicipalCase Row = NewCase();
    public bool LoseRace, FailSave;
    public MunicipalCase? PendingRow;
    public static MunicipalCase NewCase(ReportStatus status = ReportStatus.Submitted) => new()
    {
        ReportId = Guid.NewGuid(), CaseNumber = "BAL-TEST", Category = "Other",
        Department = "General Services", Description = "Test",
        Location = "Test", Status = status, CreatedAtUtc = DateTimeOffset.UtcNow.AddHours(-1)
    };
    public Task<MunicipalCase?> GetByReportIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult< MunicipalCase?>(
        id == Row.ReportId ? new MunicipalCase { ReportId = Row.ReportId, CaseNumber = Row.CaseNumber,
            Category = Row.Category, Department = Row.Department, Description = Row.Description, Location = Row.Location,
            Status = Row.Status, Version = Row.Version, CreatedAtUtc = Row.CreatedAtUtc, UpdatedAtUtc = Row.UpdatedAtUtc } : null);
    public Task<bool> TryApplyCitizenDetailsAsync(Guid id, long version, string category, string description,
        string location, long newVersion, DateTimeOffset time, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<bool> TryApplyCitizenCancellationAsync(Guid id, long version, long newVersion, DateTimeOffset time,
        CancellationToken ct = default) => throw new NotSupportedException();
    public Task<bool> TryUpdateStatusAsync(Guid id, long version, ReportStatus status, DateTimeOffset time, CancellationToken ct = default)
    {
        if (FailSave) throw new InvalidOperationException("Simulated SQL failure");
        if (PendingRow is null) throw new InvalidOperationException("Conditional update requires a verification transaction");
        if (LoseRace || PendingRow.Version != version) return Task.FromResult(false);
        PendingRow.Status = status; PendingRow.Version++; PendingRow.UpdatedAtUtc = time;
        return Task.FromResult(true);
    }
    public Task<List<MunicipalCase>> GetAllAsync(CancellationToken ct = default) => throw new NotSupportedException();
    public Task AddAsync(MunicipalCase item, CancellationToken ct = default) => throw new NotSupportedException();
    public Task UpdateAsync(MunicipalCase item, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<int> SaveChangesAsync(CancellationToken ct = default) => throw new NotSupportedException();
}
sealed class ReportRepo : Baladi.CitizenPortal.Repositories.IReportRepository
{
    public Report Row = new() { ReportId = Guid.NewGuid(), CaseNumber = "BAL-TEST", Category = "Other",
        Description = "Original complaint", Location = "Original location", CreatedAtUtc = DateTimeOffset.UtcNow.AddHours(-1) };
    public Action? BeforeUpdate;
    public bool AlwaysLoseRace;
    public Task<Report?> GetByReportIdAsync(Guid id, CancellationToken ct = default) => Task.FromResult<Report?>(
        id == Row.ReportId ? new Report { ReportId = Row.ReportId, CaseNumber = Row.CaseNumber,
            Category = Row.Category, Description = Row.Description, Location = Row.Location,
            Status = Row.Status, Version = Row.Version, CreatedAtUtc = Row.CreatedAtUtc, UpdatedAtUtc = Row.UpdatedAtUtc } : null);
    public Task<bool> TryApplyStatusAsync(CaseStatusChanged message, long expectedVersion, CancellationToken ct = default)
    {
        var callback = BeforeUpdate; BeforeUpdate = null; callback?.Invoke();
        if (AlwaysLoseRace || Row.Version != expectedVersion) return Task.FromResult(false);
        Row.Status = message.Status; Row.Version = message.Version; Row.UpdatedAtUtc = message.UpdatedAtUtc;
        return Task.FromResult(true);
    }
    public Task<List<Report>> GetAllForCitizenAsync(string citizenUserId, CancellationToken ct = default)
        => throw new NotSupportedException();
    public Task<Report?> GetByReportIdForCitizenAsync(Guid id, string citizenUserId, CancellationToken ct = default)
        => throw new NotSupportedException();
    public Task<bool> TryUpdateDetailsForCitizenAsync(Guid id, string citizenUserId, long version, string category,
        string description, string location, DateTimeOffset time, CancellationToken ct = default)
        => throw new NotSupportedException();
    public Task<bool> TryCancelForCitizenAsync(Guid id, string citizenUserId, long version, DateTimeOffset time,
        CancellationToken ct = default)
        => throw new NotSupportedException();
    public Task AddAsync(Report item, CancellationToken ct = default) => throw new NotSupportedException();
    public Task UpdateAsync(Report item, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<int> SaveChangesAsync(CancellationToken ct = default) => throw new NotSupportedException();
}
