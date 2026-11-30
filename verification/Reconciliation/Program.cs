using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.AspNetCore.DataProtection;
using Baladi.SharedContracts.Messages;
using Baladi.SharedContracts.Enums;
using CitizenDb = Baladi.CitizenPortal.Data.CitizenDbContext;
using DeskDb = Baladi.MunicipalityDesk.Data.MunicipalityDbContext;
using Desk = Baladi.MunicipalityDesk.Services;

// Explicit opt-in, unique disposable databases; never reads application configuration/secrets.
if (!args.Contains("--sql"))
{
    Console.WriteLine("Run with --sql to verify migrations and report synchronization in disposable LocalDB databases.");
    return;
}
var suffix = Guid.NewGuid().ToString("N");
string Connection(string app) => $@"Server=(localdb)\MSSQLLocalDB;Database=BaladiReconciliation_{app}_{suffix};Integrated Security=True;TrustServerCertificate=True";
await using var citizen = new CitizenDb(new DbContextOptionsBuilder<CitizenDb>().UseSqlServer(Connection("Citizen")).Options);
await using var desk = new DeskDb(new DbContextOptionsBuilder<DeskDb>().UseSqlServer(Connection("Desk")).Options);
var checks = 0;
void Check(bool ok, string name) { if (!ok) throw new Exception(name); Console.WriteLine("PASS: " + name); checks++; }
try
{
    var restored = new Dictionary<DbContext, string[]>
    {
        [citizen] = ["20261124172535_AddCaseManagement", "20261124174821_AddMunicipalBilling", "20261125175018_AddDocumentsAndPermits"],
        [desk] = ["20261124172425_AddCaseManagement", "20261124174821_AddMunicipalBilling", "20261125175018_AddDocumentsAndPermits"]
    };
    foreach (var (db, ids) in restored)
    {
        await db.GetService<IRelationalDatabaseCreator>().CreateAsync();
        var historyStore = db.GetService<IHistoryRepository>();
        await db.Database.ExecuteSqlRawAsync(historyStore.GetCreateIfNotExistsScript());
        // Temporarily skip the older feature migrations to reproduce dev's actual schema.
        foreach (var id in ids)
            await db.Database.ExecuteSqlRawAsync(historyStore.GetInsertScript(new HistoryRow(id, "8.0.22")));
    }
    // Reproduce the existing dev migration history, including its startup-managed tables.
    await citizen.GetService<IMigrator>().MigrateAsync("20261128181000_AddServicePayments");
    await Baladi.CitizenPortal.Services.PublicContentStore.EnsureAsync(citizen);
    await desk.GetService<IMigrator>().MigrateAsync("20261128142508_AddDepartmentAndAiMetadata");
    var mq = Options.Create(new Baladi.MunicipalityDesk.Messaging.RabbitMqOptions());
    await new Desk.MunicipalContentSeeder(desk, mq).SeedAsync();
    foreach (var (db, ids) in restored)
        foreach (var id in ids)
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM __EFMigrationsHistory WHERE MigrationId = {id}");
    await citizen.Database.MigrateAsync();
    await desk.Database.MigrateAsync();
    await Baladi.CitizenPortal.Services.PublicContentStore.EnsureAsync(citizen);
    await Desk.CivicSchema.EnsureAsync(desk);
    await citizen.Database.ExecuteSqlRawAsync("DELETE FROM __EFMigrationsHistory WHERE MigrationId = '20261128181000_AddServicePayments'");
    await citizen.Database.MigrateAsync();
    Check(true, "An existing payment table can be adopted without a duplicate-table failure");
    Check(!(await citizen.Database.GetPendingMigrationsAsync()).Any() && !(await desk.Database.GetPendingMigrationsAsync()).Any(), "Both migration histories upgrade to the combined version");
    foreach (var db in new DbContext[] { citizen, desk })
    {
        foreach (var entity in db.Model.GetEntityTypes())
        {
            var table = entity.GetTableName();
            if (table is null) continue;
            var store = StoreObjectIdentifier.Table(table, entity.GetSchema());
            var columns = entity.GetProperties().Select(p => p.GetColumnName(store)).Where(n => n is not null).Distinct();
            var sql = $"SELECT TOP (0) {string.Join(",", columns.Select(n => "[" + n!.Replace("]", "]]") + "]"))} FROM [{entity.GetSchema() ?? "dbo"}].[{table}]";
            await db.Database.ExecuteSqlRawAsync(sql);
        }
        Check(true, db.GetType().Name + " mapped columns exist after upgrade and startup schema setup");
    }

    var owner = "reconciliation-citizen";
    citizen.Users.Add(new Baladi.CitizenPortal.Models.CitizenUser { Id = owner, FullName = "Test Citizen", Email = "test@example.invalid", UserName = owner });
    await citizen.SaveChangesAsync();
    var protection = new EphemeralDataProtectionProvider();
    var reports = new Baladi.CitizenPortal.Services.ReportService(new Baladi.CitizenPortal.Repositories.ReportRepository(citizen), citizen,
        Options.Create(new Baladi.CitizenPortal.Messaging.RabbitMqOptions()), NullLogger<Baladi.CitizenPortal.Services.ReportService>.Instance, protection);
    var created = await reports.CreateAsync(owner, new Baladi.CitizenPortal.ViewModels.CreateReportViewModel
    { Category = "Pothole", Description = "A sample pothole needs repair.", Location = "Test street", SubmissionToken = protection.CreateProtector("Baladi.ReportSubmission.v1").Protect(Guid.NewGuid().ToString()) });
    var incoming = System.Text.Json.JsonSerializer.Deserialize<ReportCreated>((await citizen.OutboxMessages.SingleAsync(x => x.MessageId == created.MessageId)).Payload)!;
    var history = new Desk.CaseHistoryService(new Baladi.MunicipalityDesk.Repositories.CaseHistoryRepository(desk));
    var cases = new Desk.CaseService(new Baladi.MunicipalityDesk.Repositories.CaseRepository(desk), desk, mq, history,
        new Desk.NoOpStaffRealtimeNotifier(), NullLogger<Desk.CaseService>.Instance);
    await cases.CreateFromReportAsync(incoming);
    var edit = await reports.UpdateAsync(owner, new Baladi.CitizenPortal.ViewModels.EditReportViewModel
    { ReportId = incoming.ReportId, ExpectedVersion = 0, Category = "Noise Complaint", Description = "Updated sample complaint.", Location = "Test street" });
    var editMessage = System.Text.Json.JsonSerializer.Deserialize<ReportDetailsChanged>((await citizen.OutboxMessages.SingleAsync(x => x.MessageId == edit.MessageId)).Payload)!;
    await cases.UpdateStatusAsync(incoming.ReportId, ReportStatus.UnderReview, 0);
    Check(await cases.ApplyReportDetailsChangedAsync(editMessage) == "Rejected", "SQL rejects a citizen edit racing a staff decision");
    Check(await cases.ApplyReportDetailsChangedAsync(editMessage) == "Duplicate", "SQL redelivery does not repeat the rejected request");
    var response = System.Text.Json.JsonSerializer.Deserialize<CaseStatusChanged>((await desk.OutboxMessages.SingleAsync(x => x.MessageId == edit.MessageId)).Payload)!;
    var updates = new Baladi.CitizenPortal.Services.ReportStatusService(new Baladi.CitizenPortal.Repositories.ReportRepository(citizen), new Baladi.CitizenPortal.Services.NoOpCitizenRealtimeNotifier());
    await updates.ApplyAsync(response);
    var confirmed = await citizen.Reports.AsNoTracking().SingleAsync(x => x.ReportId == incoming.ReportId);
    Check(confirmed.Version == 2 && confirmed.Status == ReportStatus.UnderReview && confirmed.Category == "Pothole", "SQL citizen snapshot converges to municipal status and content");
    Check(await updates.ProcessAsync(response) == Baladi.CitizenPortal.Services.StatusProcessingResult.Duplicate, "SQL response replay is idempotent");
    Console.WriteLine($"PASS: {checks} SQL reconciliation checks.");
}
finally
{
    // These connection strings are generated above and cannot address the user's application DBs.
    await citizen.Database.EnsureDeletedAsync();
    await desk.Database.EnsureDeletedAsync();
}
