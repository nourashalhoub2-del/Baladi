# Baladi

Baladi is a municipal reporting prototype with two independent ASP.NET Core MVC applications. Citizens submit local problems in **CitizenPortal**. Municipal staff view cases and change their status in **MunicipalityDesk**. RabbitMQ carries events in both directions; the applications never call each other over HTTP or read each other's database.

The current core supports Identity accounts/roles, report submission and tracking, asynchronous edit/cancel requests, municipal status management, internal notes/history and reliable synchronization. See the final Synchronization repair section for current version authority, retry topology, verification and upgrade details. Additional municipal business features are deferred.

## Technologies and versions

| Component | Version / requirement |
| --- | --- |
| Target framework | .NET 8.0 in all three solution projects |
| SDK | .NET 8 SDK; this review used 8.0.100. No global.json pins the SDK |
| Web framework | ASP.NET Core MVC, Razor views and built-in dependency injection |
| EF Core NuGet packages | Microsoft.EntityFrameworkCore.SqlServer, Design and Tools: **8.0.22** |
| RabbitMQ NuGet package | RabbitMQ.Client **7.2.0** |
| EF CLI | dotnet-ef **8.0.22** |
| NuGet CLI | Bundled with the SDK; review used **6.8.0.122**. No separate CLI installation needed |
| Database | SQL Server 2016+; use compatibility level 130+ for EF8 JSON query support |
| Broker | RabbitMQ with management UI, quorum queues and at-least-once dead-lettering support |
| Local tools | Git, Docker, PowerShell 7 for supplied scripts; Node.js for dependency-free JavaScript checks |

SQL compatibility details are in the [EF8 documentation](https://learn.microsoft.com/en-us/ef/core/what-is-new/ef-core-8.0/breaking-changes). Package versions above are declared by the repository; this review did not perform a fresh vulnerability audit or online NuGet restore.

## Architecture

```mermaid
flowchart LR
    C[CitizenPortal MVC] --> CD[(BaladiCitizenDB)]
    C -->|ReportCreated through local outbox| R[RabbitMQ]
    R -->|ReportCreated| M[MunicipalityDesk MVC]
    M --> MD[(BaladiMunicipalityDB)]
    M -->|CaseStatusChanged through local outbox| R
    R -->|CaseStatusChanged| C
```

Each app has Controllers/Views, Services, Repositories, Models, Data and Messaging folders. Controllers handle web requests, services validate business rules, repositories perform data access, and messaging workers synchronize data. Services also use their local DbContext for outbox transaction coordination. These are logical layers inside each MVC project, not separate domain/application assemblies.

DbContexts, repositories and business services are scoped. RabbitMQ connection, topology and publisher objects are singletons. Hosted consumers and dispatchers create a DI scope for database work. Both apps reference **only SharedContracts**, not each other.

| Application | Local database | Tables it owns |
| --- | --- | --- |
| CitizenPortal | BaladiCitizenDB | Identity tables, Reports, BillingAccounts, TaxCharges, TaxPayments, FinanceInbox, OutboxMessages, EF migration history |
| MunicipalityDesk | BaladiMunicipalityDB | Staff Identity tables, Cases, notes/history, Departments, Crews, BillingAccounts, TaxCharges, TaxPayments, FinanceInbox, OutboxMessages, EF migration history |

ReportId identifies the same business report across both databases. That is data replication through events, not a shared table or cross-database relationship. Keep database names distinct when overriding configuration.

## Solution structure

```text
Baladi.sln
Baladi.CitizenPortal/
  Controllers/ Views/ ViewModels/ Services/ Repositories/
  Models/ Data/Migrations/ Messaging/ wwwroot/
Baladi.MunicipalityDesk/
  Controllers/ Views/ ViewModels/ Services/ Repositories/
  Models/ Data/Migrations/ Messaging/ wwwroot/
Baladi.SharedContracts/
  Messages/ReportCreated.cs
  Messages/CaseStatusChanged.cs
  Enums/ReportStatus.cs
verification/
  Task5/       submission JavaScript checks and historical web checks
  Task6/       status/outbox service checks with simulated transactions; historical live script
  Task7A/      current policy, outbox and lifecycle verification modes
  Task7B/      outbox SQL scripts and offline startup check
  Task7C/      final architecture checks and review report
```

SharedContracts contains no EF entities, database access or shared DbContext.

## Clone and restore

```powershell
git clone https://github.com/nourashalhoub2-del/Baladi.git
cd Baladi
dotnet restore Baladi.sln
dotnet build Baladi.sln --no-restore
dotnet tool install --global dotnet-ef --version 8.0.22
```

If dotnet-ef is already installed, check `dotnet ef --version`; use `dotnet tool update --global dotnet-ef --version 8.0.22` when needed. The review describes the local working tree; uncommitted files are not present in a fresh clone until the owner publishes them. No commit or push was performed for this review.

## Local credentials

Both projects already declare separate UserSecretsId values. In Development, set the same broker password for each app using placeholders below. Replace placeholders privately; do not commit passwords or print secret lists in shared logs.

```powershell
dotnet user-secrets set "RabbitMq:Password" "<RABBITMQ_PASSWORD>" --project Baladi.CitizenPortal
dotnet user-secrets set "RabbitMq:Password" "<RABBITMQ_PASSWORD>" --project Baladi.MunicipalityDesk
dotnet user-secrets set "SeedAdmin:Email" "admin@baladi.local" --project Baladi.MunicipalityDesk
dotnet user-secrets set "SeedAdmin:Password" "<STRONG_LOCAL_ADMIN_PASSWORD>" --project Baladi.MunicipalityDesk
```

CitizenPortal uses ASP.NET Core Identity for citizen self-registration and sign-in. MunicipalityDesk uses a separate Identity store for staff with roles **Admin**, **Manager**, and **Staff**. The first admin is created only when `SeedAdmin:Email` and `SeedAdmin:Password` are configured and no matching account exists. Citizens only see reports whose `CitizenUserId` matches the signed-in account; ownership is set server-side when a report is created.

The default broker username is `baladi`, virtual host `/`, host `localhost`, port `5672`. Override `RabbitMq:UserName` in each app if your existing account differs. Passwords are omitted from appsettings files and validated at startup. Missing credentials are configuration errors, distinct from a temporary broker outage.

User Secrets keeps development secrets outside the repository, but does **not encrypt** them. Environment variables such as `RabbitMq__Password` can override configuration; User Secrets is not a production vault. See [Microsoft's User Secrets guidance](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets?view=aspnetcore-8.0).

## SQL Server and migrations

Start an accessible SQL Server instance. Defaults use `Server=localhost`, Windows authentication, separate database names and `TrustServerCertificate=True` for local development. Grant the local developer access to the two databases. For SQL authentication, put complete connection strings in User Secrets:

```powershell
dotnet user-secrets set "ConnectionStrings:CitizenConnection" "Server=<SQL_SERVER>;Database=BaladiCitizenDB;User Id=<CITIZEN_SQL_USER>;Password=<SQL_PASSWORD>;Encrypt=True;TrustServerCertificate=True;" --project Baladi.CitizenPortal
dotnet user-secrets set "ConnectionStrings:MunicipalityConnection" "Server=<SQL_SERVER>;Database=BaladiMunicipalityDB;User Id=<MUNICIPALITY_SQL_USER>;Password=<SQL_PASSWORD>;Encrypt=True;TrustServerCertificate=True;" --project Baladi.MunicipalityDesk
```

Each app has its own `InitialCreate` and `AddOutboxMessages` migrations. Do not recreate existing databases or generate those migrations again. Review the migration files and the additive SQL scripts in `verification/Task7B/` first.

**Apply migrations only after explicit approval.** From the repository root, use configured Development connection strings:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet ef database update AddOutboxMessages --project Baladi.CitizenPortal --startup-project Baladi.CitizenPortal --context CitizenDbContext
dotnet ef database update AddOutboxMessages --project Baladi.MunicipalityDesk --startup-project Baladi.MunicipalityDesk --context MunicipalityDbContext
dotnet ef database update AddAspNetCoreIdentity --project Baladi.CitizenPortal --startup-project Baladi.CitizenPortal --context CitizenDbContext
dotnet ef database update AddAspNetCoreIdentity --project Baladi.MunicipalityDesk --startup-project Baladi.MunicipalityDesk --context MunicipalityDbContext
dotnet ef database update AddCaseNotesAndHistory --project Baladi.MunicipalityDesk --startup-project Baladi.MunicipalityDesk --context MunicipalityDbContext
```

Citizens may request edits or cancellation of their own reports only while local status is **Submitted**; requests publish through the transactional outbox (`ReportDetailsChanged`, `ReportCancelled`). Internal case notes and history exist only in **BaladiMunicipalityDB** and are not exposed to CitizenPortal.

For a fresh installation these apply InitialCreate followed by AddOutboxMessages. On an existing database they apply only missing migrations. No startup code automatically applies migrations. This review did not apply migrations or inspect the live migration history.

## RabbitMQ Docker setup

First check `docker ps -a`. If `baladi-rabbitmq` already exists, keep its data and settings; use `docker start baladi-rabbitmq` if stopped. Do not replace it, remove volumes or purge queues.

For a **new installation only**, this PowerShell example creates a persistent local broker. Replace the password placeholder with the same private value used in both applications:

```powershell
docker volume create baladi-rabbitmq-data
docker run -d --name baladi-rabbitmq --hostname baladi-rabbitmq `
  --restart unless-stopped `
  -p 127.0.0.1:5672:5672 -p 127.0.0.1:15672:15672 `
  -v baladi-rabbitmq-data:/var/lib/rabbitmq `
  -e RABBITMQ_DEFAULT_USER=baladi `
  -e RABBITMQ_DEFAULT_PASS='<RABBITMQ_PASSWORD>' `
  rabbitmq:4-management
docker exec baladi-rabbitmq rabbitmq-diagnostics -q ping
```

Open the [local management UI](http://localhost:15672) and sign in privately. This example follows the [official RabbitMQ Docker installation](https://www.rabbitmq.com/docs/download), adds persistence, and binds ports to loopback. The image's major-version tag is not an exact reproducibility pin; the installed broker image/version could not be inspected during this review. Default-user environment settings initialize a new broker; they do not reset an existing volume's credentials.

The applications declare durable topology on connection. Existing work queues are preserved; incompatible queue declarations must be investigated rather than fixed by deleting queues. Retry queues use quorum at-least-once dead-lettering with `reject-publish`, as described in the [RabbitMQ quorum documentation](https://www.rabbitmq.com/docs/quorum-queues).

## Run both applications

After local configuration and approved migrations, run these in separate terminals from the repository root:

```powershell
dotnet run --project Baladi.CitizenPortal --no-build --launch-profile http
```

```powershell
dotnet run --project Baladi.MunicipalityDesk --no-build --launch-profile http
```

- [Citizen reports](http://localhost:5128/Reports)
- [Municipal cases](http://localhost:5292/Cases)

These launch profiles set Development so User Secrets loads. Stop each process with Ctrl+C. Each app can run while its peer is stopped. A configured but unavailable broker does not prevent web startup or local SQL operations; pending outbox events wait in SQL Server. SQL Server itself must be available for local writes.

## Message catalogue

JSON contracts use MessageId for event identity and ReportId for the business report. Status values serialize as numeric ReportStatus values. Retries preserve the same payload and MessageId.

| Message type | Direction | Exchange | Routing key | Receiving queue |
| --- | --- | --- | --- | --- |
| ReportCreated | CitizenPortal → MunicipalityDesk | baladi.events (topic) | report.created | municipality.cases.queue |
| ReportDetailsChanged | CitizenPortal → MunicipalityDesk | baladi.events (topic) | report.details.changed | municipality.cases.queue |
| ReportCancelled | CitizenPortal → MunicipalityDesk | baladi.events (topic) | report.cancelled | municipality.cases.queue |
| CaseStatusChanged | MunicipalityDesk → CitizenPortal | baladi.events (topic) | case.status.changed | citizen.updates.queue |

ReportCreated carries CaseNumber, Category, Description, Location and CreatedAtUtc. CaseStatusChanged carries CaseNumber, Status, increasing Version and UpdatedAtUtc. SharedContracts defines both contracts and ReportStatus.

| Destination | Retry exchange / queue | Dead-letter exchange / queue |
| --- | --- | --- |
| MunicipalityDesk | baladi.events.retry.v2 / municipality.cases.retry.v2.queue | baladi.events.deadletter / municipality.cases.dlq |
| CitizenPortal | baladi.events.retry.v2 / citizen.updates.retry.v2.queue | baladi.events.deadletter / citizen.updates.dlq |

Retry/dead-letter exchanges are direct and reuse each message's routing key. Retry/DLQ transfers are infrastructure operations, **not extra business message types**.

## Reliable messaging and the Outbox

1. CitizenPortal validates a report and saves the report plus ReportCreated outbox row in one EF SQL transaction. Submission-token replay returns the existing report without creating another event.
2. MunicipalityDesk validates allowed transitions and performs a conditional SQL update against the expected Version. It saves Status, incremented Version, UpdatedAtUtc and CaseStatusChanged outbox row in one explicit transaction. A stale or unsuccessful update produces no event.
3. Each background dispatcher reads due, unpublished rows inside a fresh DI scope. A transaction-owned SQL application lock prevents overlapping dispatchers against the same app database. It publishes stored JSON bytes without double serialization.
4. Publication uses persistent messages, `mandatory: true` and tracked publisher confirmations. Only confirmed, routable publication is marked PublishedAtUtc. That marker means the broker accepted the event, not that the other app processed it.
5. Failed publications remain in SQL. Attempts/LastError/NextAttemptAtUtc record progress. Backoff is 5, 10, 20, 40, 80, 160, then 300 seconds, capped indefinitely. Passes are limited to 20 messages with a two-second polling delay. The outer publication timeout is 30 seconds; the confirm wait is capped at 15 seconds.
6. Consumers use prefetch 1 and manual acknowledgements. They ACK after successful local processing, a harmless duplicate/outdated result, or a confirmed transfer to retry/DLQ. A failed transfer leaves the original unacknowledged.
7. Transient processing failures get three delayed retries after the initial attempt, with a five-second broker TTL. Invalid/conflicting messages and exhausted retries go to retained DLQs. Original bytes/identifiers survive forwarding. DLQs have no automatic consumer.
8. Duplicate ReportCreated deliveries do not create another case or reset progress. CitizenPortal ignores exact duplicate/older versions; conditional SQL updates prevent races. MunicipalityDesk remains authoritative for status.

This is **at-least-once delivery**. A crash after broker confirmation but before the SQL publication marker commits can cause another publication with the same MessageId. Idempotent consumers make that safe for current operations; exactly-once delivery is not claimed. Consumers reconnect every five seconds; established RabbitMQ connections also enable automatic recovery. Cancellation stops background loops, with unacknowledged/pending work retained.

## Build and tests actually executed in Task 7C and the verification repair

| Check | Real result |
| --- | --- |
| `dotnet build Baladi.sln --no-restore` | Passed: 0 warnings, 0 errors |
| `dotnet build verification/Task6/Task6.Verification.csproj --no-restore` | Passed after updating verification for the Outbox API: 0 warnings, 0 errors |
| `dotnet run --project verification/Task6 --no-build` | 205 service checks passed; verification-only transaction/save doubles, no live SQL or RabbitMQ |
| `node verification/Task7C/architecture-checks.cjs` | 25 source/configuration checks passed |
| `dotnet run --project verification/Task7A --no-restore -- --outbox-only` | 25 model/migration/consumer/idempotency checks passed; no live SQL/broker access |
| Same verification project with `--policy-only` | 13 reliability policy checks passed |
| Same verification project with `--lifecycle-only` | Both consumers and both dispatchers stopped within the ten-second deadlines against unreachable endpoints |
| `node verification/Task5/report-create.test.cjs` | Passed: validation, double-click guard, page-cache restoration and no-jQuery fallback |
| `./verification/Task7B/Verify-OfflineStartup.ps1` | Both home pages returned HTTP 200 with unreachable broker endpoints; launched apps stopped |
| EF `migrations has-pending-model-changes` for each DbContext | Both match migration snapshots; this does not establish applied migration state |
| `dotnet test Baladi.sln --no-build --no-restore` | Exited successfully, but the solution has no test-SDK projects; this is not an executed unit-test suite |
| Legacy Task6 compile failure reported in the initial review | **Resolved**: obsolete direct-publisher assertions/fake replaced with current DbContext/outbox-result assertions |

In the initial Task7C review, live broker verification could not proceed because the session could not read local User Secrets; Docker inspection was also denied. These were environment restrictions, not passing broker tests. Live broker/SQL integration was not rerun during the verification repair. Earlier result files under Task6/Task7A/Task7B are historical evidence and were not counted as new live test results. No migration was applied, test record deleted, queue purged, or Git commit/push performed. All application/test processes started for the review and repair were stopped.

The Task6 repair changes verification and documentation only. Current executed checks have no failures. Its transaction doubles check service coordination, including simulated outbox-save and pre-commit failures; they do not validate real SQL rollback, an ambiguous commit, publisher confirms or broker outage/recovery. See the [updated Task6 verification guide](verification/Task6/Task6Guide.md). The historical live PowerShell script was not rerun and still needs review for outbox timing before reuse.

## Manual verification still required

Use only labelled synthetic reports and retain their records/messages. Apply pending migrations only with approval. Use the existing container, database and queues.

1. **Normal round trip:** submit one report, record ReportId/CaseNumber, and confirm one municipal case appears. Change Submitted → UnderReview; refresh CitizenPortal until status/version become UnderReview/1. Inspect both outbox rows for PublishedAtUtc and cleared retry/error fields.
2. **Offline report:** `docker stop baladi-rabbitmq`; restart both apps and submit a new report. Confirm the report and one unpublished ReportCreated row coexist in CitizenDB, with retries recorded. Restart CitizenPortal while the broker remains offline and verify the same MessageId survives. `docker start baladi-rabbitmq`; allow up to five minutes plus recovery/processing time for automatic case creation and publication marking.
3. **Offline status:** stop RabbitMQ, change a valid municipal status once, and verify status/version/timestamp and pending CaseStatusChanged in MunicipalityDB. CitizenPortal stays at the previous version. Start RabbitMQ and verify automatic synchronization without repeating the change.
4. **Concurrency/validation:** open two status forms for the same version; save one, then submit the stale one. Expect a concurrency warning and no second event. Invalid transitions produce no update/event. Replaying a citizen form produces no second report/event.
5. **Duplicate publication:** stop both apps, reset only a selected published synthetic outbox row's PublishedAtUtc and NextAttemptAtUtc to NULL, retaining its payload/MessageId, then restart. Expect another attempt and publication marker, one municipal case, no progress reset and no citizen status regression. Repeat in both directions.
6. **Retry/DLQ:** in the management UI publish a synthetic malformed JSON message with the correct routing key, persistent delivery and a unique message_id. It should appear in the matching DLQ, with preserved bytes/identity and a sanitized reason. Use requeue when inspecting. Controlled transient faults should show initial processing plus up to three retries before DLQ. Do not purge queues or replay unrelated failures.
7. **Transactions/shutdown:** under a debugger, interrupt a synthetic municipal update after its conditional UPDATE but before commit; SQL should roll back both state and event. Test Ctrl+C while consuming/publishing and restart; pending work should recover safely. Also test broker restart while consumers are actively handling messages and two app instances competing for the dispatcher lock.

In each app's own database, substitute a synthetic ReportId to inspect the outbox:

```sql
DECLARE @ReportId uniqueidentifier = '<REPORT_GUID>';
SELECT MessageId, MessageType, RoutingKey, CreatedAtUtc, PublishedAtUtc,
       Attempts, NextAttemptAtUtc, LastError
FROM dbo.OutboxMessages
WHERE JSON_VALUE(Payload, '$.ReportId') = CONVERT(nvarchar(36), @ReportId);
```

Check the matching Reports or Cases row in that same database. A non-null PublishedAtUtc alone does not prove the consumer committed. Keep RabbitMQ running and stop any apps you start after testing. Full SQL crash/rollback, live broker recovery, retry TTL/DLQ transfer, publisher nack/return and in-flight shutdown tests have **not** been rerun in Task7C.

## Known bugs and limitations

- **Historical tooling:** Task6's standalone service verification project now compiles and passes with outbox assertions. Its old live result file is historical, and older web scripts still assume pre-outbox timing and local tool locations; those scripts are not current live-test evidence.
- **Citizen ownership:** reports created before the Identity migration may have a null `CitizenUserId` and will not appear in any citizen account until backfilled. Pre-migration anonymous reports are not automatically assigned.
- **Staff accounts:** only admins can create staff users through MunicipalityDesk. There is no public staff registration endpoint.
- **Eventual consistency:** retries can reorder events; latest status versions converge, but no full intermediate transition history is retained. UI refresh is needed to see received changes.
- **Clock dependence:** status timestamps assume reasonably synchronized UTC clocks. Clock rollback can make a newer version fail timestamp validation and enter a DLQ.
- **Operational work remains:** no automatic DLQ replay, alerts, outbox cleanup, permanent-publish-failure dashboard, reconciliation or historical-report backfill. Published rows and retained failures accumulate. Data backups/retention need an operational policy.
- **Throughput and availability:** dispatch is serialized per database and holds a SQL transaction during a broker attempt. Sustained new traffic can delay older backed-off messages. A single broker/container and local SQL instances are not a high-availability deployment.
- **Deployment checks remain:** live credentials, effective overridden database separation, applied migrations and broker image/topology were not inspected. Defaults are separate, but configuration overrides could point both apps at the same database. A fresh restore and package vulnerability audit were not executed.
- **Shutdown is best effort:** cancellation paths pass isolated tests; live in-flight shutdown and severe network stalls remain manual checks. Forced termination can redeliver messages.

## Professor requirements and next phase

The supplied core architecture checklist is implemented in source; runtime evidence and remaining manual checks are detailed in [the final review](verification/Task7C/ArchitectureReview.md). The original professor rubric is not present in this checkout, so requirements beyond the supplied list cannot be certified.

The case module has four business contracts: ReportCreated, ReportDetailsChanged, ReportCancelled and CaseStatusChanged. Billing adds three, appointments add two and document/permit requests add three, bringing the current total to twelve. The middle two are citizen change requests; only MunicipalityDesk assigns confirmed versions. Retry queues, DLQs and the outbox are infrastructure, not additional business contracts.

Identity authentication, citizen ownership, staff roles, internal notes and case history are implemented. Remaining features include employee/department assignment, citizen feedback, attachments, notifications and municipal dashboards. Possible future contracts such as CaseAssigned and CitizenFeedbackSubmitted are proposals only; they are not implemented. Task7C adds documentation and verification, not these features.


## Synchronization repair (current behavior)

This section supersedes older Phase 1/Task7C descriptions of edit/cancel synchronization above.

- MunicipalityDesk registers one `MunicipalityEventsConsumer` for its shared work queue. It dispatches by routing key, then checks the typed message envelope. The three older typed consumers remain available for isolated historical checks but are not registered as hosted consumers.
- Citizen edits and cancellations enqueue requests without changing the portal's confirmed data or version. The existing request `Version` means requested next revision (expected municipality revision + 1). Ownership and local eligibility checks still apply.
- MunicipalityDesk is the sole version authority after report creation. It conditionally accepts a request only at the expected version while Submitted. Both accepted and rejected requests advance the municipal revision and emit a complete `CaseStatusChanged` snapshot, atomically with history/outbox writes. Staff updates also emit full snapshots. A stale/future request gets an explicit decision rather than being silently discarded; the citizen may retry after reviewing confirmed data.
- The response uses the incoming request's MessageId. A persisted municipal outbox response is the durable duplicate receipt, so keep those rows (or migrate receipts to an inbox before adding cleanup). Concurrent processing uses conditional SQL updates; a failed compare retries against fresh state. A request arriving before creation gets bounded retries, then retained DLQ handling if creation is still absent.
- CitizenPortal applies newer authoritative snapshots, including content, and ignores older versions. The details screen shows confirmed state, with guidance to refresh. Request rejection is recorded in municipal case history; a dedicated citizen request-outcome notification is a future UX enhancement.
- Replayed creation messages compare stable case identity and creation time, not content that may have been edited later.
- Both apps use `baladi.events.retry.v2` with `municipality.cases.retry.v2.queue` and `citizen.updates.retry.v2.queue`. Retry queues omit `x-dead-letter-routing-key`, preserving original routing keys. This also avoids incompatible redeclarations of the old shared retry queue. Work queues and DLQs keep their names; no existing queue is deleted or purged.

### Upgrade and verification

Deploy/restart both applications together; do not run old and new municipal consumers against the same queue. No database schema migration is required by this repair. Previously queued edit/cancel messages may have been produced after optimistic local mutations by the old portal: inspect pending outboxes, legacy retry queues and DLQs, and reconcile affected reports before upgrading a populated deployment. Do not bulk replay or purge old failures. New versioned retry queues do not automatically migrate legacy retry contents. These changes do not repair pre-existing divergent records automatically.

Run the focused verification with:

```powershell
dotnet restore verification/Phase21/Phase21.Verification.csproj
dotnet build verification/Phase21/Phase21.Verification.csproj --no-restore -m:1
dotnet verification/Phase21/bin/Debug/net8.0/Phase21.Verification.dll
```

Latest local result: build succeeded with 0 warnings and 0 errors; all 29 focused checks passed. The suite uses EF InMemory and repository/channel doubles. It checks routing/envelope validation, accepted edits/cancellation, duplicate receipts, stale/future requests, authoritative response content, no optimistic citizen mutation, late responses and retry declaration arguments. It does not prove SQL transaction rollback, SQL compare-and-swap concurrency, broker delivery or publisher confirmations. Historical scripts and counts above describe prior code and are not fresh evidence for this repair.

Before the team relies on the repair, run the live round trip, simultaneous citizen/staff actions, duplicate delivery, broker outage/recovery and retry/DLQ checks against labelled synthetic data. No live databases or broker settings were changed as part of this source repair.

### Main remaining modules

Case management, simulated taxes/fees, appointments, documents/permits and SignalR alert banners are implemented as described below. Main remaining modules:

1. Dashboard charts, statistics and PDF/Excel exports (including aggregate SLA reporting).
2. External AI API for suggested complaint classification/department, reviewed by staff.
3. Extend live alert banners with automatic row updates and durable notification history if needed.
4. Remaining entity CRUD, interface polish, security/integration checks, updated documentation and final demo.


## Case management module

### Included behavior

- Citizens can attach **one optional PNG/JPEG photo at report creation**, at most 512 KB and 4096 pixels per side. Extension and browser MIME are ignored; signature/frame dimensions are checked server-side. This is bounded format validation, not antivirus scanning or full raster decoding. Photo replacement/removal is not part of the edit workflow.
- Photo bytes travel in `ReportCreated` through RabbitMQ and are stored in **each app's own SQL database**. The other application is never called to fetch a photo. Both consumers allow a bounded 1 MB JSON payload for base64 overhead. List queries exclude photo bytes. Photos are served via authenticated controller actions, with citizen ownership checks, no-store caching and nosniff headers; there are no public upload URLs or shared file paths.
- Admin/Manager users manage departments and crews at `/Operations`. Departments have configurable normal SLA hours. Both entities can be edited/deactivated; referenced entities cannot be deleted. A referenced crew cannot be moved to a different department. Historical case display names/deadlines are snapshots and do not change when a catalog entry is renamed.
- Municipal staff use **Manage assignment & schedule** from case details. Cases have Low/Normal/High/Urgent priority, an optional department, responsible employee and/or crew, a planned visit and resolution deadline. Crew/department consistency, active catalog entries and staff role/lockout status are checked. Crews represent named teams, not a separate employee membership roster.
- Assignment does not silently change the case's status. To move to Assigned/InProgress, select a department and an employee or crew first. Resolved/Closed/Rejected/Cancelled cases cannot be reassigned. Status transitions continue through the existing status form.
- New reports receive a normal deadline of creation + 72 hours. In Manage case, clearing the deadline recalculates it from creation time and the selected department's normal SLA: Low = twice normal, Normal = normal, High = min(normal,24h), Urgent = min(normal,4h). An explicit deadline overrides that calculation and cannot precede creation. Changing priority alone preserves the entered deadline. All form times are **UTC**. A new/changed visit must be in the future and have an assigned employee or crew. Scheduling is one planned visit per case; resource capacity/overlap optimization and a calendar are outside this module.
- Staff see SLA states Not set / Within deadline / Overdue / Met / Resolved late / Not applicable. First transition to Resolved records completion time; later request rejection or closure must preserve it. Legacy completed records without completion times show that the time is unavailable, rather than claiming an SLA result. Existing rows are not automatically backfilled with guessed deadlines.
- Cases can be filtered by case number/location, status, priority, department and overdue-only. Filtering currently operates on the loaded case list; pagination and query-side filtering can be added when data volume warrants it.
- Management changes save the case, actor audit history and full citizen snapshot outbox event together. A version concurrency token protects management edits against other staff or asynchronous citizen requests. `CaseStatusChanged` has additive management fields and `HasManagementSnapshot`; older events without that flag preserve existing metadata. Citizen detail pages show the confirmed department, priority, employee/crew, visit and deadline after synchronization/refresh. Internal notes remain private.

### Database setup (when ready)

Both projects include an additive `AddCaseManagement` migration. It adds nullable photo/management fields, Normal priority defaults, departments/crews and restricted assignment foreign keys. Existing data is retained. **The migrations were generated, not applied during development.** After reviewing connection strings, apply the latest migrations:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet ef database update --project Baladi.CitizenPortal
dotnet ef database update --project Baladi.MunicipalityDesk
```

Restart both apps on the same code version. Admin/Manager creates a department (for example Roads, 72 hours) and a crew, and Admin creates a staff account if needed. Submit a labelled synthetic report with a small photo, open its municipal case, set responsibility/priority/visit/deadline, and refresh the citizen's details after the outbox publishes. Then move UnderReview -> Assigned -> InProgress -> Resolved and inspect completion/SLA/history.

### Verification and limits

Latest case-management verification: build passed with **0 warnings and 0 errors**, **72 checks passed**, and both EF models match their migration snapshots. The expanded `verification/Phase21` executable covers the synchronization repair and case management with EF InMemory, repository/channel doubles and Razor rendering. It checks photo validation/ownership/storage, message size, assignment rules, inactive/invalid selections, stale/concurrent writes, management snapshots, referenced catalog deletion/movement, SLA calculations and rendered forms/pages. Run the restore/build/executable commands in the synchronization section above. This does not establish live SQL rollback, applied migrations, actual broker delivery, browser layout or outage recovery.

When Docker/SQL are available, verify the full photo and assignment round trip, citizen access isolation, two simultaneous staff edits, a staff update racing a citizen request, broker outage/recovery, retry/DLQ and SQL transaction rollback. No live service or database was changed for this module. Full SignalR, AI, dashboards/exports, payments, appointments and permits remain separate tasks.


## Municipal taxes, fees and simulated payments

### User workflow

1. A signed-in citizen opens **Taxes & fees** (`/Billing`) and clicks **Activate billing profile**. The name/email are explicitly shared with the municipal billing desk through an outbox event. This works for both existing and newly registered citizens. Activation is one-time and does not create a second Identity account. Billing profile name/email are snapshots at activation; later Identity profile changes do not automatically update the billing directory in this version.
2. Admin/Manager opens **Taxes & fees** (`/Taxes`) and **Issue charge**. Select an activated citizen, Tax or Fee, a description, amount, USD/LBP and a future due date/time in UTC. Staff can read the ledger and payment records; only Admin/Manager can issue or void charges.
3. Citizen refreshes `/Billing` after synchronization to see the charge. Outstanding balances are displayed separately per currency, without conversion. Past-due unpaid charges are labelled overdue.
4. **Simulate payment** offers Approved/Declined demo outcomes. No card fields, bank credentials, external payment provider or real money are involved. Full payment only; the amount and currency always come from the stored charge. A protected token binds the payment form to the citizen, charge and unique attempt.
5. The local attempt remains Pending and the amount remains outstanding until MunicipalityDesk confirms a decision through RabbitMQ. Approved simulation marks the municipal charge Paid; declined simulation keeps it Unpaid and allows another attempt after confirmation. Citizen details show attempt outcomes and clearly labelled demo receipts.
6. Admin/Manager may void an Unpaid charge with a reason. Issued charge details/amount/currency are immutable; correct them by voiding and issuing a replacement. Paid/voided charges and payment records are retained, not deleted. This module does not calculate statutory tax rates, recurring assessments, interest, refunds or partial payments.

### Messages and storage

| Contract | Direction | Routing key | Receiving queue |
| --- | --- | --- | --- |
| BillingAccountPublished | CitizenPortal -> MunicipalityDesk | billing.account.published | municipality.finance.queue |
| TaxChargeChanged | MunicipalityDesk -> CitizenPortal | tax.charge.changed | citizen.finance.queue |
| TaxPaymentSubmitted | CitizenPortal -> MunicipalityDesk | tax.payment.submitted | municipality.finance.queue |

All use the configured topic exchange (`baladi.events` by default). `TaxChargeChanged` is the complete authoritative snapshot for issuance, voiding and payment decisions. It includes an optional PaymentId/outcome/reason. Finance events use `AggregateId` for the broker correlation ID (account ID for enrollment, charge ID otherwise); report events continue using ReportId. Stored publishers support both forms.

Each app has its own BillingAccounts, TaxCharges, TaxPayments and FinanceInbox tables and uses its existing local OutboxMessages. Portal account ownership links only to the portal's local Identity user. The municipality receives only the billing directory fields it needs; it does not read CitizenDB. Separate finance work queues each have one finance dispatcher, plus durable versioned retry/DLQ topology using the existing reliable consumer machinery. Existing report queues/consumers remain in place.

Issuance and payment forms have replay tokens; one portal charge can have only one pending attempt. MunicipalityDesk alone assigns the confirmed charge Version. Portal LocalRevision protects local payment submissions against incoming snapshots; municipal Version protects payment decisions against concurrent voids. A losing write rolls back through EF's SQL transaction and is retried by the consumer or reviewed by the user. Accepted/declined/rejected payment results, municipal charge state and the response outbox row are saved together. These SQL guarantees still require live integration testing below.

Duplicates are detected through payment IDs and inbox receipts. Older snapshots cannot regress the charge, but their payment attempt outcome is still handled when appropriate. A payment arriving after a void/previous payment is explicitly Rejected; the returned snapshot clears the matching citizen pending flag. Retain financial records, response outboxes and inbox receipts for deduplication/audit; automated cleanup, reconciliation and DLQ replay are not included. No email/SMS messages are sent.

### Database setup and checks

Both projects include **AddMunicipalBilling** after AddCaseManagement. These migrations create new local tables, decimal(18,2) amounts, unique reference/ownership indexes and restricted local foreign keys. No existing application tables are deleted. Migrations were generated but **not applied**. When your SQL configuration is ready, use the latest `dotnet ef database update --project ...` commands in the case-management section; they apply all pending migrations. Run/restart both applications on the same version so all new queues and bindings are declared.

Current local verification: solution/verification build passed with **0 warnings and 0 errors** and the expanded Phase21 executable passed **106 checks**. Billing checks cover profile publication, charge issuance/replays, citizen ownership, amount tampering, duplicate/pending payments, declined-payment retries, paid/void state protection, concurrent writes, dedicated dispatcher envelopes and Razor page rendering. Tests use separate EF InMemory stores, serialized contracts and doubles, not a live broker or SQL Server; they do not establish SQL atomic rollback, applied schema, broker confirmations, actual delayed retries or browser layout.

When Docker and SQL Server are available, test the full enrollment -> charge -> declined payment -> retry -> accepted receipt round trip. Stop RabbitMQ after submitting a payment, verify the local attempt/outbox stay pending, restart it and verify one municipal payment decision and one citizen receipt. Test two simultaneous payment forms, payment/void races, two different citizen accounts, duplicate delivery, actual SQL rollback and finance retry/DLQ handling using labelled synthetic data. Inspect each app's own database and retain test messages/records. Live services were not started or modified during this implementation.


## Real-time alerts (SignalR)

Both applications expose an authenticated `/updates` SignalR hub. Municipal connections require Admin/Manager/Staff roles. After a consumer successfully processes a report or billing event, the relevant page receives a generic StateChanged hint. Citizen delivery targets only the owning Identity user's connections (looked up in the citizen app's own database); municipal hints target authenticated staff. No report, billing or personal data is broadcast in the hint.

A local JavaScript client uses SignalR JSON over WebSockets, with negotiation, fragmented-frame handling, ping replies and reconnect. No CDN or browser library download is needed. A live banner tells users an update is available without overwriting a draft form. Confirmed records are displayed when the user refreshes; automatic row replacement is not included. Alerts are best effort and not stored: reconnect/disconnected periods can miss hints, while all authoritative data remains in SQL and the existing Outbox/RabbitMQ path. WebSocket support is required; long-polling fallback is not implemented.

Run `node verification/Phase21/live-updates.test.cjs` for browser-client behavior checks. Live authenticated hub delivery, ownership isolation and broker-driven updates still require integration testing when SQL/RabbitMQ are available. No database migration is needed for this module.


## Municipal appointments

### Citizen and staff flow

- Citizens open **Appointments** (`/Appointments`), request a visit with a short purpose and preferred UTC time, and track their own requests/details. The request includes the signed-in account's name/email, read server-side. Billing activation is not required. A request is not a confirmed booking until a municipal decision arrives.
- Visits are fixed **30-minute slots**, beginning on the hour or half-hour, in the next 365 days. All screens explicitly use UTC. Browser `datetime-local` fields are interpreted as UTC, not converted from local time.
- Admin/Manager/Staff users review requests in MunicipalityDesk. **Approve** reserves the original preferred time with an available municipal employee. **Reschedule** sets a new future slot/employee. **Reject** releases any reservation. A citizen-visible note/instructions is required for each decision. Expired preferred times cannot be approved; they can be rescheduled or rejected. Rejected requests cannot reopen; citizens may submit a new request.
- Staff choices are limited to municipal-role accounts that are not currently locked out. Staff can manage appointments for other municipal employees. Department-specific permissions, configurable office hours/holidays, variable visit duration, citizen cancellation/editing and calendar integration are outside this module. Latest decision, decision-maker ID and timestamp are stored; a full appointment decision-history log is not yet included.
- A filtered **unique employee + scheduled UTC slot index** protects simultaneous requests from reserving the same slot. The service also checks for conflicts to return a helpful message. Uniform aligned 30-minute slots make unique-slot protection sufficient for overlap prevention within this module; it does not coordinate with case-management crew visits or external calendars.

### Communication and consistency

| Contract | Direction | Routing key | Receiving queue |
| --- | --- | --- | --- |
| AppointmentRequested | CitizenPortal -> MunicipalityDesk | appointment.requested | municipality.appointments.queue |
| AppointmentChanged | MunicipalityDesk -> CitizenPortal | appointment.changed | citizen.appointments.queue |

Both use the configured topic exchange, existing transactional local Outboxes, manual-ack reliable consumers and delayed retry/DLQ handling. Each appointment queue has one typed consumer. The publishers use AggregateId as the correlation ID. No app calls the other app or reads the other's database. Portal ownership links only to its own Identity user; the municipal app receives name/email snapshots, not portal credentials or Identity tables.

Protected form tokens bind replayed citizen submissions to one appointment ID/owner. Duplicate request deliveries compare original immutable details and never reset progress. MunicipalityDesk controls confirmed Version values. Optimistic concurrency rejects stale staff forms and simultaneous decisions. State changes/reservations and decision outbox rows are saved in one EF SaveChanges transaction. The portal applies newer decision snapshots, ignores older versions and rejects conflicting same-version content. Requests delayed beyond their preferred time are retained for review rather than discarded.

After consumers save an update, existing SignalR hints alert municipal staff or the specific appointment owner. Citizens refresh to see confirmed state, as with existing alert banners. Alerts remain best effort; the appointment state and pending messages remain durable independently.

### Setup and verification

Both applications include additive **AddMunicipalAppointments** migrations creating their own Appointments table and local constraints. Migrations are generated but **not applied**. When your local SQL setup is ready:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet ef database update --project Baladi.CitizenPortal
dotnet ef database update --project Baladi.MunicipalityDesk
```

Restart both apps on the same version so the appointment queues/retry bindings are declared. As a citizen submit a labelled synthetic request for tomorrow on a half-hour boundary. As staff approve it with an employee, refresh citizen details, reschedule it, then reject it and verify that the slot is released. Try a second request for the same employee/slot, two stale staff forms, a different citizen's details URL, and broker outage/recovery.

Focused local result: both apps/Phase21 verification build with **0 warnings/errors**; **146 checks pass** across the accumulated modules, including appointment ownership/tokens, approve/reschedule/reject round trips, expired delivery, duplicates, stale/concurrent writes, conflict checks, envelope validation, model unique-index metadata and Razor rendering. EF InMemory does not enforce SQL filtered unique indexes or prove SQL transaction rollback: real simultaneous different-request booking, SQL constraints/atomicity, authenticated hub delivery and RabbitMQ outage/retry behavior still require live integration testing. No live database or queue was modified during implementation.

The two applications now use distinct Identity cookie names so signing into the municipal website does not overwrite the citizen login on the same localhost browser. Existing sessions may need to sign in again after this upgrade.


## Documents and permits

### User workflow and scope

- Citizen **Documents & permits** (`/Permits`) shows only that Identity user's requests. **New request** selects a demo type (ResidenceCertificate, BuildingPermit, BusinessPermit or OtherDocument), subject, details and 1�2 supporting files. Name/email come from the signed-in account, not posted form fields. These are project request categories, not a specification of statutory eligibility or official forms; use synthetic documents for demonstrations.
- Staff Admin/Manager/Staff users receive the request and local copies of accepted attachments. From details they may mark UnderReview, ask for more information (NeedsInformation), approve or reject with a citizen-visible note. Staff decisions have a separate PermitReviews history with actor ID, timestamp, status and version. Approved/Rejected requests are terminal.
- A citizen whose confirmed status is NeedsInformation can reply with a required note and up to two optional supporting files. One submission may be pending at a time. A reply does not optimistically change confirmed status. The municipality accepts it only at the expected version while still NeedsInformation, then moves it to UnderReview. If staff changed/finalized the request in the meantime, the reply is explicitly rejected and the current status is sent back. Citizens see each submission's accepted/rejected outcome and reason.
- Accepted files are retained by both apps in their own database. Rejected reply files stay in the citizen's private request but are not added to the municipal request. Replayed forms/messages do not add duplicate requests or files. Final approval records the request reference/status; this module does not generate an official certificate, signed permit PDF, fee assessment, e-signature, expiry/renewal workflow or deletion/retention automation.

### Uploads and access

Each file is limited to **256 KB**; each submission to **two files**; a citizen request to **20 saved files** including rejected submissions. A text-only reply remains possible at the file limit. PNG/JPEG images also use the existing maximum 4096-pixel-per-side check. Browser MIME type/extension are ignored. PDF header/end markers or image signature/frame dimensions determine the canonical type. This is bounded format validation, not a complete PDF/image decoder or antivirus scanner.

The reader enforces both declared length and actual streamed byte count. File IDs and SHA-256 hashes are verified when messages are consumed. Filenames are reduced to safe basenames and canonical extensions. Two maximum-size files plus JSON/base64 overhead fit below the existing 1 MB consumer bound. HTTP multipart requests are bounded to 1 MB.

Attachment bytes are stored in private varbinary columns, never in wwwroot, shared folders, absolute filesystem paths or cross-app URLs. List/details queries load file metadata only; dedicated authenticated download actions load the bytes. Citizen downloads check request ownership and return 404 for other users. Municipal downloads require a municipal role. All downloads use canonical MIME, Content-Disposition attachment, nosniff and no-store; PDFs are not rendered inline by the application. There are no public attachment links.

### Messaging and consistency

| Contract | Direction | Routing key | Receiving queue |
| --- | --- | --- | --- |
| PermitRequestSubmitted | CitizenPortal -> MunicipalityDesk | permit.request.submitted | municipality.permits.queue |
| PermitInformationSubmitted | CitizenPortal -> MunicipalityDesk | permit.information.submitted | municipality.permits.queue |
| PermitRequestChanged | MunicipalityDesk -> CitizenPortal | permit.request.changed | citizen.permits.queue |

Use the configured topic exchange and AggregateId correlation. Each side has a dedicated permit consumer; the municipal consumer dispatches the two request types by routing key. The existing Outbox, confirmed publishing, retry/DLQ and manual acknowledgement flow are reused, without peer HTTP calls or shared database access.

The portal has separate LocalRevision concurrency protection for pending submissions and received snapshots. MunicipalityDesk alone assigns confirmed Version values. Protected tokens bind initial requests/replies to owner, request, expected version and submission ID. Initial reception, accepted/rejected reply receipts, files, request changes and response outbox rows are persisted with one EF SaveChanges transaction. Staff review changes/history/outbox are likewise saved together. Submission rows are durable duplicate receipts; do not remove them or their response outboxes without a retention/reconciliation design.

The portal handles submission outcomes even when their response snapshot arrives after a newer decision, so a delayed receipt clears its own pending flag without reverting an approval/rejection. Initial request replay compares immutable original data and attachment hashes, not current review status. Staff and consumer updates compete through the same municipal version token. SignalR hints target the owning citizen and carry no document data; staff hints remain role restricted. Users refresh to view confirmed changes.

### Setup and verification

Each application includes an additive **AddDocumentsAndPermits** migration creating its own PermitRequests, PermitSubmissions and PermitAttachments tables; MunicipalityDesk also has PermitReviews. Foreign keys are local and restricted, and review versions/references are uniquely indexed. These migrations were generated but **not applied**. When SQL setup is ready, apply all pending migrations using the existing `dotnet ef database update --project Baladi.CitizenPortal` and `--project Baladi.MunicipalityDesk` commands, then restart both apps on the same version.

Current local result: build with **0 warnings/errors** and **197 accumulated checks passed**. New checks cover byte/size/type/hash/name validation, full private file copying, owner-only downloads, replay, additional-information acceptance/rejection, late receipts, terminal decisions, concurrent/stale staff writes, review history, typed dispatch/envelopes, owner-only hints and Razor forms/encoded content. The verifier uses separate EF InMemory stores, serialized contracts and doubles. It does not prove SQL rollback/constraints, real authenticated HTTP routing, browser layout or broker delivery/retry; those remain live integration checks.

For a synthetic demo, submit a small sample PDF, ask for more information, reply with a small PNG and approve. Verify each database has its own accepted bytes and no public upload path. Also test a second citizen's file URL, simultaneous staff review/reply, malformed/oversized uploads, duplicate delivery, broker outage with pending receipt, delayed initial/supplemental acknowledgements, SQL rollback and permit retry/DLQ retention. All source development left live databases and queues untouched.
