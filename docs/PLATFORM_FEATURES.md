# Baladi platform features (final delivery)

## Applications

| Project | Role |
| --- | --- |
| **Baladi.CitizenPortal** | Citizen registration/login, complaint CRUD (edit/cancel while Submitted), status tracking, AI-assisted classification API, SignalR status updates |
| **Baladi.MunicipalityDesk** | Staff login (Admin/Manager/Staff), case inbox, status workflow, internal notes/history, dashboard/reports, exports, SignalR case notifications |
| **Baladi.SharedContracts** | Message contracts, `ReportStatus`, `DepartmentCatalog`, `ComplaintCategoryCatalog` |

## Dashboard and reporting (MunicipalityDesk)

- **Route:** `/Dashboard` (default site route after login).
- **KPIs:** submitted, pending review, in progress, resolved, rejected, cancelled; optional average resolution hours.
- **Charts:** status distribution, categories, departments, monthly create/resolve trend (Chart.js, live DB queries).
- **Filters:** UTC date range, department, category.
- **Exports:** Excel (ClosedXML), PDF (PdfSharpCore); respect active filters.

## AI-assisted classification (CitizenPortal)

- **Endpoint:** `POST /api/complaint-assistant/suggest` (authorized citizens).
- **Configuration:** `AiClassification` section — `ApiKey`, `Endpoint`, `Model`, `TimeoutSeconds` (User Secrets / environment).
- **Behavior:** OpenAI-compatible chat completion when key present; otherwise keyword/rule fallback via `DepartmentCatalog`.
- **UI:** Create report form — suggestions displayed; user confirms category/department; optional `SuggestedDepartment` stored on report.

## Real-time updates (SignalR)

| App | Hub | Clients |
| --- | --- | --- |
| CitizenPortal | `/hubs/reports` | Group per citizen user id — `ReportStatusUpdated` |
| MunicipalityDesk | `/hubs/staff-cases` | Shared staff group — `CaseCreated`, `CaseStatusUpdated` |

Notifiers are invoked from `ReportStatusService` (citizen) and `CaseService` / `ReportCreatedConsumer` (staff). Verification projects use no-op notifiers.

## Authentication and authorization

- Separate Identity stores; citizens cannot access staff areas; staff roles enforced on cases, dashboard, hubs, and admin user management.
- Report ownership enforced server-side via `CitizenUserId`.

## Messaging (unchanged core + Phase 2.1)

Business types: `ReportCreated`, `CaseStatusChanged`, `ReportDetailsChanged`, `ReportCancelled`.

See root `README.md` for exchange names, routing keys, outbox dispatch, retry/DLQ policy.

## New migrations

```powershell
dotnet ef database update --project Baladi.CitizenPortal --context CitizenDbContext
dotnet ef database update --project Baladi.MunicipalityDesk --context MunicipalityDbContext
```

Includes `AddSuggestedDepartmentToReports` (citizen) and `AddDepartmentAndAiMetadata` (municipality `Cases.Department`).

## Configuration secrets (never commit)

```powershell
dotnet user-secrets set "AiClassification:ApiKey" "<KEY>" --project Baladi.CitizenPortal
dotnet user-secrets set "AiClassification:Endpoint" "https://api.openai.com/v1/chat/completions" --project Baladi.CitizenPortal
dotnet user-secrets set "AiClassification:Model" "gpt-4o-mini" --project Baladi.CitizenPortal
```

Existing RabbitMQ and `SeedAdmin` secrets remain as documented in `README.md`.

## Automated verification (executed on final platform branch)

| Suite | Result |
| --- | --- |
| `verification/Task6` | **250** checks PASS |
| `verification/Task7A --outbox-only` | **25** checks PASS |
| `verification/Phase21` | **10** checks PASS |
| `dotnet build Baladi.sln` | PASS (0 warnings/errors) |
| `verification/E2E/Invoke-BaladiSmoke.ps1` | PASS (live SQL + RabbitMQ; both apps running) |

Retry queues are **per routing key** (e.g. `municipality.cases.report_created.retry.queue`) so multi-event work queues declare without `PRECONDITION_FAILED` conflicts.

Live RabbitMQ integration (`Task7A` full lifecycle) requires a running broker and should run with **both MVC apps stopped** to avoid consumer contention on shared queues.

## System architecture

```mermaid
flowchart TB
    subgraph CitizenPortal
        CP_UI[MVC + SignalR client]
        CP_DB[(BaladiCitizenDB)]
        CP_Out[Outbox dispatcher]
        CP_Hub[ReportUpdatesHub]
    end
    subgraph MunicipalityDesk
        MD_UI[MVC Dashboard + SignalR]
        MD_DB[(BaladiMunicipalityDB)]
        MD_Out[Outbox dispatcher]
        MD_Hub[StaffCasesHub]
    end
    RMQ[RabbitMQ baladi.events]
    CP_UI --> CP_DB
    CP_Out --> RMQ
    RMQ --> MD_DB
    MD_Out --> RMQ
    RMQ --> CP_DB
    CP_Hub -.-> CP_UI
    MD_Hub -.-> MD_UI
```

## Known limitations

- Department on legacy municipal rows defaults to **General Services** via migration default; re-categorization does not auto-update department on existing cases.
- PDF export lists up to 40 rows per file; full sets use Excel.
- AI quality depends on external API; fallback is heuristic only.
- Screenshots are not stored in the repository; capture from local runs for presentations.