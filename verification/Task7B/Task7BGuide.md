# Task 7B — Transactional Outbox

## Implementation

Each MVC application owns OutboxMessages in its existing, separate SQL Server database. SharedContracts still contains only contracts/enums. No dependency or application project was added.

OutboxMessage has MessageId (non-generated GUID primary key), MessageType (200 characters), RoutingKey (255), required JSON Payload, CreatedAtUtc, nullable PublishedAtUtc, Attempts, nullable NextAttemptAtUtc and nullable LastError (2000). SQL checks reject negative attempts and invalid JSON. A filtered index on NextAttemptAtUtc/CreatedAtUtc covers unpublished rows.

ReportService preserves validation, protected submission tokens, SQL ReportId uniqueness and case-number collision retries. It stages the report and serialized ReportCreated on the same scoped CitizenDbContext used by ReportRepository. One SaveChanges writes both INSERTs; EF Core's default relational transaction commits both or rolls both back. Each collision retry rebuilds the payload with the new case number, retaining the same MessageId. Replaying a submitted form returns the existing report without another event.

CaseService preserves allowed transitions and expected-Version validation. It opens an explicit transaction on the same scoped MunicipalityDbContext used by CaseRepository. The conditional UPDATE matches ReportId/Version, increments Version and sets Status/UpdatedAtUtc. Zero affected rows raises a concurrency exception. The serialized CaseStatusChanged is inserted and SaveChanges/Commit complete the transaction. An unsuccessful UPDATE or outbox failure rolls back the status change. Neither request service calls RabbitMQ.

Each registered OutboxPublisherService:

- Opens a fresh DI scope and SQL transaction for each message.
- Acquires a transaction-owned exclusive sys.sp_getapplock named Baladi.OutboxDispatcher with zero lock timeout. SQL scopes this lock to the database, so overlapping processes for the same application serialize dispatch. Failure to acquire skips the pass. Commit, rollback and connection loss release it.
- Reads unpublished rows with no retry time or a due retry time, ordered by retry time, creation time and MessageId.
- Reuses RabbitMqPublisher/connection/topology. PublishStoredAsync sends UTF-8 bytes of the stored JSON directly, retaining MessageId, message type, ReportId correlation and routing key. It verifies payload/envelope identifier agreement.
- Awaits persistent, mandatory publication on a channel with publisher confirmations and tracking enabled. Unroutable returns, nacks, connection failures and timeouts fail the attempt. PublishedAtUtc is set only after the await succeeds.
- Saves an attempt count and sanitized exception classification on failure. Delays are 5, 10, 20, 40, 80, 160, then 300 seconds, capped at 300 indefinitely. Success clears NextAttemptAtUtc/LastError. Attempts counts committed tries, including the successful try.
- Handles at most 20 messages per pass and waits two seconds between passes. A 30-second linked timeout bounds publication including setup; the publisher also bounds the confirm wait at 15 seconds. Database failures are logged and retried on the next pass.
- Supports cancellation. An interrupted/failed SQL transaction leaves the event pending; in-flight attempt metadata may roll back with it. It never deletes pending or published messages.

The blocking RabbitMqInitializationService was removed. Consumers already initialize topology inside a reconnect loop with a five-second delay. They retry the first connection and recover established connections. The outbox publisher also initializes topology before publication. A broker outage therefore does not stop the web host. Configuration validation still requires valid settings. Local operations need SQL Server and the approved migrations.

Success UI messages say the operation was saved and synchronization is pending with automatic retry. This describes the local commit, not proof that the other application processed the event.

## Reliability limits

Delivery is at least once, not exactly once. A crash after confirmed publication but before committing PublishedAtUtc can publish the event again. A lost confirmation can do the same. All retries retain the original MessageId.

Existing consumers remain safe: MunicipalityDesk matches ReportId and checks original report data; duplicates do not reset municipal status/version. CitizenPortal compares Version, status and timestamp; exact duplicates are ignored and older versions cannot overwrite newer state. Conditional updates protect concurrent consumption. Existing bounded consumer retries and DLQs are unchanged.

SQL transaction/application locks are held during broker attempts. This favors simplicity over throughput. There is no distributed transaction with RabbitMQ, strict cross-message ordering, cleanup policy, operator dashboard or alerting. A newer due event may pass an older backed-off event; CitizenPortal accepts newer authoritative versions. Permanent publication faults remain pending with capped retries and require operator repair. Consumer failures can still end in the existing DLQ even when PublishedAtUtc is populated. SQL outages prevent local writes and defer dispatch. Do not manually edit/delete pending rows during dispatch.

Historical reports are not backfilled. Old pre-outbox synchronization failures need separate explicit repair.

## Migration commands — generated, NOT applied

Run PowerShell from the solution directory. The existing EF tool was found here:

```powershell
$ef = Join-Path $env:TEMP 'baladi-ef-8.0.22/dotnet-ef.exe'
& $ef migrations add AddOutboxMessages --project Baladi.CitizenPortal --startup-project Baladi.CitizenPortal --context CitizenDbContext --output-dir Data/Migrations
& $ef migrations add AddOutboxMessages --project Baladi.MunicipalityDesk --startup-project Baladi.MunicipalityDesk --context MunicipalityDbContext --output-dir Data/Migrations
```

Those migrations are already present; do not generate them again. With dotnet-ef 8.0.22 on PATH, replace `& $ef` with `dotnet ef`. Review the migration files and supplied SQL scripts. Forward scripts only create OutboxMessages, constraints/index and migration-history entries.

**Only after approval**, apply the existing migrations to the existing databases using configured connection strings (never paste credentials):

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
& $ef database update AddOutboxMessages --project Baladi.CitizenPortal --startup-project Baladi.CitizenPortal --context CitizenDbContext
& $ef database update AddOutboxMessages --project Baladi.MunicipalityDesk --startup-project Baladi.MunicipalityDesk --context MunicipalityDbContext
```

No automatic Migrate/EnsureCreated call was added. No migration was applied during this task.

## Automated verification

```powershell
dotnet build Baladi.sln --no-restore
dotnet run --project verification/Task7A --no-restore -- --outbox-only
dotnet run --project verification/Task7A --no-build -- --policy-only
& $ef migrations has-pending-model-changes --project Baladi.CitizenPortal --context CitizenDbContext --no-build
& $ef migrations has-pending-model-changes --project Baladi.MunicipalityDesk --context MunicipalityDbContext --no-build
./verification/Task7B/Verify-OfflineStartup.ps1
```

The outbox mode reuses the existing verification project. Its 25 checks inspect both EF models, generated SQL and consumer duplicate/outdated handling without opening SQL/broker connections. The existing 13 policy checks cover bounded consumer retries, DLQ classification and identifier preservation. These do not prove live SQL rollback or broker-confirm behavior.

The offline-startup script uses synthetic unreachable broker/SQL endpoints and HTTP ports 18128/18129; it stops every process it starts in finally. It tests the home page, not database writes. Task 6 service verification has since been updated for the Outbox API and passes 205 checks with simulated transactions. Its historical live script/results are not current outbox integration evidence.

## Completed checks and deferred checks

- Complete solution build: passed, zero warnings/errors.
- Outbox/model/duplicate/idempotency/invalid-transition checks: 25 passed.
- Existing consumer reliability policy checks: 13 passed.
- Both EF models match their generated migration snapshots.
- Both home pages returned HTTP 200 using unreachable broker endpoints; all launched processes stopped.
- Live report/status writes during broker outage, recovery, SQL rollback and dispatch overlap are documented below for execution after migration approval. They were not run against unmigrated databases.
- No migration applied, database recreated, historical report republished, queue deleted/purged, or Git commit/push performed.

## Manual test: normal report and status synchronization

Run this and subsequent manual tests **after migration approval/application**. Keep existing SQL Server/Docker data volumes; never purge queues or recreate databases.

Start each app in its own PowerShell window:

```powershell
dotnet run --project Baladi.CitizenPortal --no-build --launch-profile http
dotnet run --project Baladi.MunicipalityDesk --no-build --launch-profile http
```

1. Open http://localhost:5128/Reports/Create. Submit one synthetic Other report named Task 7B normal plus a unique suffix. Record ReportId and CaseNumber from Details. The page says saved, synchronization pending.
2. Open http://localhost:5292/Cases and refresh until that CaseNumber appears. Verify original report data, Submitted status and version 0.
3. In SQL Server Management Studio connect privately to CitizenConnection's existing database. Substitute the recorded GUID:

```sql
DECLARE @ReportId uniqueidentifier = 'REPLACE-WITH-REPORT-GUID';
SELECT ReportId, CaseNumber, Status, Version FROM dbo.Reports WHERE ReportId = @ReportId;
SELECT MessageId, MessageType, RoutingKey, CreatedAtUtc, PublishedAtUtc,
       Attempts, NextAttemptAtUtc, LastError,
       JSON_VALUE(Payload, '$.ReportId') AS ReportId,
       JSON_VALUE(Payload, '$.MessageId') AS PayloadMessageId
FROM dbo.OutboxMessages
WHERE JSON_VALUE(Payload, '$.ReportId') = CONVERT(nvarchar(36), @ReportId);
```

4. Expect exactly one ReportCreated row for that submission, matching MessageId in payload/envelope, non-null PublishedAtUtc, Attempts >= 1 and cleared retry/error fields. RabbitMQ acceptance is not proof of consumption; the municipal case is that proof.
5. Change municipal status Submitted -> UnderReview. The page reports local success and pending synchronization. Refresh CitizenPortal until status/version become UnderReview/1.
6. In MunicipalityConnection's database run the equivalent query with dbo.Cases instead of dbo.Reports. Expect CaseStatusChanged with PublishedAtUtc populated. Check JSON Status/Version against the saved case. Re-submit the original citizen form/token: no second report or ReportCreated row.

## Manual test: broker outage, offline report, recovery

Use the existing Docker container name; previous guides use baladi-rabbitmq:

```powershell
$docker = 'C:/Program Files/Docker/Docker/resources/bin/docker.exe'
& $docker ps --format '{{.Names}}'
& $docker stop baladi-rabbitmq
```

1. Restart both web apps while RabbitMQ is stopped. Both should start and home/report/case pages should respond (SQL stays running).
2. Create a synthetic report named Task 7B offline plus a unique suffix. Expect local success and pending synchronization. Record ReportId/CaseNumber.
3. Run the citizen SQL query. Verify the report and exactly one pending ReportCreated row exist. PublishedAtUtc is null. Allow a publication attempt; Attempts rises, LastError is populated and NextAttemptAtUtc moves forward. No municipal case exists yet.
4. Restart CitizenPortal while the broker remains stopped. The same pending row/MessageId must survive.
5. Restart RabbitMQ:

```powershell
& $docker start baladi-rabbitmq
```

6. Keep both apps running. Allow the current retry delay (maximum 300 seconds), plus recovery/processing time. Do not resubmit. Verify automatic case creation and that the original outbox row receives PublishedAtUtc with cleared retry/error fields.
7. No queue deletion/purge or historical republishing is needed.

## Manual test: offline municipal status

1. Select the synthetic Submitted case and record Version.
2. Stop RabbitMQ. Optionally restart MunicipalityDesk while it is offline.
3. Change Submitted -> UnderReview once. Verify local status, Version + 1 and UpdatedAtUtc changed together, and one municipal CaseStatusChanged row for that version has PublishedAtUtc null.
4. CitizenPortal should still show the old status. Wait for a failed attempt and check retry metadata.
5. Restart RabbitMQ. Without repeating the change, verify the same MessageId is published/marked and CitizenPortal receives the new version.
6. Open two UpdateStatus forms for the same current version. Save a legal transition in one, then submit the stale other form. Expect a concurrency warning and no extra event for the stale request. Invalid/no-op/terminal transitions also produce no event.

## Manual test: duplicate publication safety

Use only the new synthetic reports. Stop both apps so no dispatcher is holding a transaction. In the appropriate existing database reset one already-published synthetic event to simulate a lost publication marker:

```sql
DECLARE @MessageId uniqueidentifier = 'REPLACE-WITH-SYNTHETIC-EVENT-MESSAGE-GUID';
UPDATE dbo.OutboxMessages
SET PublishedAtUtc = NULL, NextAttemptAtUtc = NULL
WHERE MessageId = @MessageId AND PublishedAtUtc IS NOT NULL;
```

1. Record ReportId, CaseNumber, MessageId, consumer status/version and row count before restarting.
2. For ReportCreated, first progress the municipal case to UnderReview or later. Restart both apps after resetting that citizen outbox row. Expect the same MessageId republished and marked again. MunicipalityDesk still has exactly one case and preserves progress.
3. Repeat for municipal CaseStatusChanged. CitizenPortal keeps the same current status/version (or a newer one), with no duplicate report or regression. Logs report Duplicate or Outdated. Attempts on the reset row increases.
4. This simulates the crash window without changing payload/MessageId. A real crash between confirmation and SQL commit has the same consequence.

## Manual test: rollback and overlapping dispatchers

For a SQL transaction check, use only a synthetic operation under a debugger. In CaseService break after TryUpdateStatusAsync returns true but before SaveChanges/Commit, then terminate that app. From a separate SQL session after termination verify the original status/version and absence of the new event. In ReportService break before SaveChanges and terminate: neither new report nor event should exist. Both INSERTs use one EF SaveChanges transaction.

To check dispatch serialization, start a second instance of one app against the same database on a different HTTP port. Create pending synthetic work during an outage, then restore RabbitMQ. All instances use the same database application lock; only one dispatches at a time. Inspect logs/SQL markers. A crash/lost confirmation may still duplicate publication; this lock does not promise exactly-once delivery.

Stop manually started apps with Ctrl+C when finished. Leave existing containers, queues and data intact; restart RabbitMQ if this test stopped it.
