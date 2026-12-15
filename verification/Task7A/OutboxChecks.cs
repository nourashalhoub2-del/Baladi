using System.Text.Json;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.DataProtection;
using Baladi.CitizenPortal.ViewModels;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Services;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Services;
using Baladi.SharedContracts.Enums;
using Baladi.SharedContracts.Messages;
using Baladi.MunicipalityDesk.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

internal static class OutboxChecks
{
    public static async Task RunAsync()
    {
        var count = 0;
        void Check(bool condition, string name)
        {
            if (!condition) throw new Exception("FAIL: " + name);
            Console.WriteLine("PASS: " + name); count++;
        }
        await using var citizen = new CitizenDbContext(new DbContextOptionsBuilder<CitizenDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        await using var municipality = new MunicipalityDbContext(new DbContextOptionsBuilder<MunicipalityDbContext>()
            .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options);
        foreach (var db in new DbContext[] { citizen, municipality })
        {
            var entity = db.Model.GetEntityTypes().Single(e => e.ClrType.Name == "OutboxMessage");
            Check(entity.FindPrimaryKey()!.Properties.Single().Name == "MessageId", db.GetType().Name + ": MessageId primary key");
            Check(entity.GetProperties().Count() == 9, "All nine outbox fields");
            Check(entity.FindProperty("Payload")!.IsNullable == false
                && entity.FindProperty("PublishedAtUtc")!.IsNullable, "Required payload, nullable published time");
            Check(entity.GetIndexes().Single().GetFilter() == "[PublishedAtUtc] IS NULL", "Filtered pending index");
            var migrator = db.GetService<IMigrator>();
            var script = migrator.GenerateScript(db.Database.GetMigrations().First(), db.Database.GetMigrations().Last());
            Check(script.Contains("CREATE TABLE [OutboxMessages]") && !script.Contains("DROP TABLE")
                && !script.Contains("DELETE FROM") && !script.Contains("INSERT INTO [OutboxMessages]"), "Migration only adds outbox; no historical backfill or table deletion");
            Check(script.Contains("ISJSON([Payload]) = 1") && script.Contains("[Attempts] >= 0"), "SQL constraints generated");
            var due = db.GetType() == typeof(CitizenDbContext)
                ? citizen.OutboxMessages.Where(m => m.PublishedAtUtc == null && (m.NextAttemptAtUtc == null || m.NextAttemptAtUtc <= DateTimeOffset.UtcNow)).ToQueryString()
                : municipality.OutboxMessages.Where(m => m.PublishedAtUtc == null && (m.NextAttemptAtUtc == null || m.NextAttemptAtUtc <= DateTimeOffset.UtcNow)).ToQueryString();
            Check(due.Contains("[PublishedAtUtc] IS NULL") && due.Contains("[NextAttemptAtUtc]"), "Due-message query translates to SQL");
        }
        var cases = new CaseState();
        var caseService = new CaseService(new TestCaseRepository(cases), municipality,
            Options.Create(new Baladi.MunicipalityDesk.Messaging.RabbitMqOptions()),
            new Baladi.MunicipalityDesk.Services.CaseHistoryService(
                new Baladi.MunicipalityDesk.Repositories.CaseHistoryRepository(municipality)),
            new Baladi.MunicipalityDesk.Services.NoOpStaffRealtimeNotifier(),
            NullLogger<CaseService>.Instance);
        var created = new ReportCreated
        {
            MessageId = Guid.NewGuid(), ReportId = Guid.NewGuid(), CaseNumber = "BAL-OUTBOX-CHECK",
            Category = "Other", Description = "Outbox duplicate test", Location = "Test",
            CreatedAtUtc = DateTimeOffset.UtcNow.AddHours(-1)
        };
        Check(await caseService.CreateFromReportAsync(created), "First ReportCreated creates case");
        var row = cases.Rows[created.ReportId];
        row.Status = ReportStatus.InProgress; row.Version = 3; row.UpdatedAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1);
        Check(!await caseService.CreateFromReportAsync(created), "Repeated ReportCreated safely ignored");
        Check(cases.Rows.Count == 1 && row.Status == ReportStatus.InProgress && row.Version == 3,
            "Duplicate creation preserves municipal progress");
        var reports = new ReportState(); reports.Seed(created.ReportId, created.CaseNumber);
        var statusService = new ReportStatusService(new TestReportRepository(reports),
            new Baladi.CitizenPortal.Services.NoOpCitizenRealtimeNotifier());
        var changed = new CaseStatusChanged
        {
            MessageId = Guid.NewGuid(), ReportId = created.ReportId, CaseNumber = created.CaseNumber,
            Status = row.Status, Version = row.Version, UpdatedAtUtc = row.UpdatedAtUtc!.Value
        };
        Check(await statusService.ProcessAsync(changed) == StatusProcessingResult.Applied, "First status event applied");
        Check(await statusService.ProcessAsync(changed) == StatusProcessingResult.Duplicate, "Republished status safely detected");
        changed = new CaseStatusChanged { MessageId = Guid.NewGuid(), ReportId = created.ReportId,
            CaseNumber = created.CaseNumber, Version = 1, Status = ReportStatus.UnderReview,
            UpdatedAtUtc = changed.UpdatedAtUtc };
        Check(await statusService.ProcessAsync(changed) == StatusProcessingResult.Outdated, "Older event cannot overwrite newer state");
        Check(reports.Rows[created.ReportId].Version == 3, "Duplicate/outdated status leaves version intact");
        var protection = new EphemeralDataProtectionProvider();
        var reportService = new ReportService(new TestReportRepository(reports), citizen,
            Options.Create(new Baladi.CitizenPortal.Messaging.RabbitMqOptions()),
            NullLogger<ReportService>.Instance, protection);
        var form = new CreateReportViewModel
        {
            SubmissionToken = protection.CreateProtector("Baladi.ReportSubmission.v1").Protect(created.ReportId.ToString()),
            Category = "Other", Description = "Valid duplicate form description", Location = "Test location"
        };
        var replay = await reportService.CreateAsync("test-citizen-user", form);
        Check(replay.IsReplay && replay.Report.ReportId == created.ReportId && !citizen.ChangeTracker.HasChanges(),
            "Submission replay stages no report or outbox insert");
        try
        {
            await caseService.UpdateStatusAsync(created.ReportId, ReportStatus.Submitted, row.Version);
            throw new Exception("Invalid transition accepted");
        }
        catch (ValidationException)
        {
            Check(!municipality.ChangeTracker.Entries<OutboxMessage>()
                .Any(entry => entry.State is EntityState.Added or EntityState.Modified),
                "Invalid transition stages no outbox event");
        }
        try
        {
            await caseService.UpdateStatusAsync(created.ReportId, ReportStatus.Resolved, row.Version - 1);
            throw new Exception("Stale version accepted");
        }
        catch (DbUpdateConcurrencyException)
        {
            Check(!municipality.ChangeTracker.Entries<OutboxMessage>()
                .Any(entry => entry.State is EntityState.Added or EntityState.Modified),
                "Stale version stages no outbox event");
        }
        var payload = JsonSerializer.Serialize(created);
        Check(JsonDocument.Parse(payload).RootElement.GetProperty("MessageId").GetGuid() == created.MessageId,
            "Serialized event preserves original identifier");
        Console.WriteLine($"PASS: {count} outbox/model/consumer checks; no SQL connections or broker access.");
    }
}
