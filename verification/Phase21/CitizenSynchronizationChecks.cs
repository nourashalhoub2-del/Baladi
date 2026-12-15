using System.Reflection;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Models;
using Baladi.CitizenPortal.Repositories;
using Baladi.CitizenPortal.Services;
using Baladi.CitizenPortal.ViewModels;
using Baladi.SharedContracts.Enums;
using Baladi.SharedContracts.Messages;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

static class CitizenSynchronizationChecks
{
    public static async Task Run(Action<bool, string> check)
    {
        await using var db = new CitizenDbContext(new DbContextOptionsBuilder<CitizenDbContext>()
            .UseInMemoryDatabase("citizen-regressions")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options);
        var repository = DispatchProxy.Create<IReportRepository, CitizenRepositoryDouble>();
        var fake = (CitizenRepositoryDouble)(object)repository;
        var row = fake.Row;
        var service = new ReportService(repository, db,
            Options.Create(new Baladi.CitizenPortal.Messaging.RabbitMqOptions
            { ReportDetailsChangedRoutingKey = "report.details.changed", ReportCancelledRoutingKey = "report.cancelled" }),
            NullLogger<ReportService>.Instance, new EphemeralDataProtectionProvider());
        await service.UpdateAsync("citizen", new EditReportViewModel
        {
            ReportId = row.ReportId, CaseNumber = row.CaseNumber, ExpectedVersion = 0,
            Category = "Pothole", Description = "A changed description", Location = "A changed location"
        });
        check(row.Version == 0 && row.Description == "Original", "Citizen edit does not advance confirmed version or content");
        await service.CancelAsync("citizen", row.ReportId, 0);
        check(row.Version == 0 && row.Status == ReportStatus.Submitted, "Citizen cancellation waits for confirmation");
        check(await db.OutboxMessages.CountAsync() == 2, "Both citizen requests durably queued in local outbox");

        var status = new ReportStatusService(repository, new NoOpCitizenRealtimeNotifier());
        var now = DateTimeOffset.UtcNow;
        var snapshot = new CaseStatusChanged
        {
            MessageId = Guid.NewGuid(), ReportId = row.ReportId, CaseNumber = row.CaseNumber,
            Status = ReportStatus.Submitted, Version = 2, UpdatedAtUtc = now,
            Category = "Pothole", Description = "Confirmed edit", Location = "Confirmed location",
            HasManagementSnapshot = true, Priority = CasePriority.High, DepartmentName = "Roads",
            CrewName = "Road crew", AssignedStaffName = "Employee", ScheduledForUtc = now.AddHours(1),
            SlaDueAtUtc = now.AddHours(4)
        };
        check(await status.ProcessAsync(snapshot) == StatusProcessingResult.Applied
            && row.Description == "Confirmed edit", "Authoritative snapshot applies content and Submitted status");
        check(row.Priority == CasePriority.High && row.DepartmentName == "Roads"
            && row.CrewName == "Road crew" && row.ScheduledForUtc == snapshot.ScheduledForUtc,
            "Confirmed management metadata reaches the citizen report");
        check(await status.ProcessAsync(snapshot) == StatusProcessingResult.Duplicate, "Response replay is idempotent");
        var older = new CaseStatusChanged
        {
            MessageId = Guid.NewGuid(), ReportId = row.ReportId, CaseNumber = row.CaseNumber,
            Status = ReportStatus.UnderReview, Version = 1, UpdatedAtUtc = now.AddSeconds(-1)
        };
        check(await status.ProcessAsync(older) == StatusProcessingResult.Outdated && row.Version == 2,
            "Late older response cannot regress confirmed state");
    }
}

public class CitizenRepositoryDouble : DispatchProxy
{
    public Report Row { get; } = new()
    {
        ReportId = Guid.NewGuid(), CitizenUserId = "citizen", CaseNumber = "BAL-TEST",
        Category = "Other", Description = "Original", Location = "Original",
        CreatedAtUtc = DateTimeOffset.UtcNow.AddHours(-1)
    };
    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        switch (method!.Name)
        {
            case "GetByReportIdForCitizenAsync":
            case "GetByReportIdAsync": return Task.FromResult<Report?>(Row);
            case "TryApplyStatusAsync":
                var m = (CaseStatusChanged)args![0]!;
                if (Row.Version != (long)args[1]!) return Task.FromResult(false);
                Row.Status = m.Status; Row.Version = m.Version; Row.UpdatedAtUtc = m.UpdatedAtUtc;
                if (m.HasManagementSnapshot)
                {
                    Row.Priority = m.Priority; Row.DepartmentName = m.DepartmentName;
                    Row.AssignedStaffName = m.AssignedStaffName; Row.CrewName = m.CrewName;
                    Row.ScheduledForUtc = m.ScheduledForUtc; Row.SlaDueAtUtc = m.SlaDueAtUtc;
                    Row.ResolvedAtUtc = m.ResolvedAtUtc;
                }
                Row.Category = m.Category ?? Row.Category;
                Row.Description = m.Description ?? Row.Description;
                Row.Location = m.Location ?? Row.Location;
                return Task.FromResult(true);
            default: throw new InvalidOperationException("Unexpected repository mutation: " + method.Name);
        }
    }
}
