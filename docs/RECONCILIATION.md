# Reconciliation of our feature PRs with dev

Baseline: `dev` commit `1547864`. Integration branch: `codex/reconcile-dev-features`.

This branch combines the changes from PRs #2–#7 with the newer platform. It keeps the newer office-capacity appointment calendar rather than installing the earlier staff-slot appointment implementation. AI, localization, dashboards, exports, public content, sandbox payments and their existing contracts remain available.

## Restored functionality

- One dispatcher handles all three report event types on the municipal case queue. Retry queues remain separate for each routing key, including finance and permit events.
- Only the municipality increments confirmed report versions. Citizen edits/cancellations queue requests; accepted or rejected requests return an authoritative snapshot. Response IDs provide durable deduplication through the outbox.
- Report photos, real staff-controlled priorities, department/employee/crew assignment, scheduling, SLA deadlines and protected photo downloads.
- Department/crew CRUD through **Departments & crews**. The existing **Departments and staff** summary remains available. Staff must configure responsibility before assigning a case.
- Municipal taxes: citizens activate their billing profile; Admin/Manager issue or void charges; citizens simulate payments and receive confirmed receipts. The newer service/utility sandbox payment screens remain separate. Dashboard revenue includes accepted tax payments once, grouped separately by category and currency.
- Documents/permits: private supporting uploads, staff review, requests for additional information, supplementary submissions, review history, version checks and owner-restricted downloads. Existing **My Documents** still lists receipts and appointment references and links to the permit workflow.
- Generic SignalR update hints for the restored modules, alongside the newer dashboard/report/calendar hubs. Hints do not replace unsaved form content.

## Database setup

Stop the two applications before upgrading their schemas. Restore packages and run the normal EF upgrades with your existing local connection strings:

```powershell
dotnet restore Baladi.sln
dotnet ef database update --project Baladi.CitizenPortal
dotnet ef database update --project Baladi.MunicipalityDesk
```

The original feature migration IDs are retained so installations that already applied them do not recreate their tables. The two `ReconcileFeatureModels` migrations record the combined snapshots; feature migrations own the restored schema. Startup-managed public/civic tables are excluded from EF schema generation and retain the existing startup setup.

`AddServicePayments` now has the discovery attributes required by EF. It adopts an existing manually created payment table instead of trying to recreate it. Startup setup continues to add its civic payment columns.

The earlier staff-slot appointment tables, if already present in an old local database, are not deleted or imported into the office-capacity calendar. Current dev appointments remain in their existing civic tables.

## Verification

Run from the repository root:

```powershell
dotnet build Baladi.sln
dotnet test Baladi.Tests/Baladi.Tests.csproj --filter "FullyQualifiedName!~DatabaseFlowTests&FullyQualifiedName!~RabbitDeliveryTests&FullyQualifiedName!~GeminiLiveTests"
dotnet run --project verification/Phase21/Phase21.Verification.csproj
node verification/Phase21/live-updates.test.cjs
dotnet run --project verification/Reconciliation/Reconciliation.Verification.csproj -- --sql
dotnet ef migrations has-pending-model-changes --project Baladi.CitizenPortal
dotnet ef migrations has-pending-model-changes --project Baladi.MunicipalityDesk
```

The SQL reconciliation check explicitly opts into LocalDB and creates two unique `BaladiReconciliation_*` databases. It reproduces dev's schema history, upgrades it, checks every mapped column, verifies a report edit/staff-status race and response replay, and deletes those temporary databases in `finally`. It does not load application connection strings or secrets.

The excluded test classes access configured SQL, RabbitMQ or Gemini and require separate integration setup. They are not part of the isolated unit-test claim.

## Still requires demonstration

- A live two-website RabbitMQ test, including downtime/restart and delivery recovery.
- Browser checks of restored workflows in the newer interface, mobile layouts and Arabic/French screens. Restored module labels are currently English.
- Gemini success with the team's configured credentials.
- Final screenshots, demo recording and a requirements review. This integration does not certify the entire project as finished.

Review and merge this combined PR into dev before merging any older PR independently. It contains the older feature branch history and resolves overlapping implementations in one place. No merge into dev is performed by the reconciliation itself.
