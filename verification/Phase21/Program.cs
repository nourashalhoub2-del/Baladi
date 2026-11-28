using System.ComponentModel.DataAnnotations;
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

Console.WriteLine($"PASS: {passed} Phase 2.1 checks.");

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
        CancellationToken ct = default) => throw new NotSupportedException();
}