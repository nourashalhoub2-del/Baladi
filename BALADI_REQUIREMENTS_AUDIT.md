# Baladi — requirements audit

Audit date: 2026-11-28. Source of truth: repository behavior (`README.md`, `docs/PLATFORM_FEATURES.md`, controllers, models, messaging, verification projects) plus the evaluation checklist in the completion brief. Statuses reflect **code that exists and prior recorded verification**, not a fresh end-to-end run in this session.

Legend:

- **COMPLETE AND VERIFIED** — implemented and a recorded automated or live check passed in this repository.
- **IMPLEMENTED BUT NOT VERIFIED** — implemented; this session did not re-execute the check.
- **PARTIALLY IMPLEMENTED** — some of the expected behavior exists.
- **MISSING** — no working feature.

Historical evidence (not re-run in this audit session): `docs/PLATFORM_FEATURES.md` records Task6 (250), Task7A `--outbox-only` (25), Phase21 (10), and `verification/E2E/Invoke-BaladiSmoke.ps1` as PASS on an earlier branch. Those results are cited where relevant and are **not** treated as a new verification.

---

## 1. User accounts and roles

| | |
| --- | --- |
| Required | Citizen self-registration and login. Staff login. Roles Admin / Manager / Staff. Citizens cannot access staff areas. Staff management for admins. |
| Existing | Separate Identity stores. `CitizenPortal/Controllers/AccountController.cs` (Register, Login, Logout, Profile). `MunicipalityDesk/Controllers/AccountController.cs`. `AdminUsersController` (Admin only). `RoleNames`, `StaffIdentitySeeder`. Case and dashboard controllers use `[Authorize(Roles = StaffAreaRoles)]`. Report ownership via `CitizenUserId`. |
| Missing | Forgot-password and reset for citizens and staff. Email confirmation is not enforced (`SignIn` happens immediately after register). No show/hide password UX requirement yet. |
| Tested | Smoke script covers citizen registration and staff paths historically. Not re-run in this session. |
| Status | **IMPLEMENTED BUT NOT VERIFIED** (core accounts). Password reset: **MISSING**. |

## 2. Content management

| | |
| --- | --- |
| Required | Create, read, update, and withdraw domain content (complaints), with ownership rules. |
| Existing | `ReportsController`: Create, Index, Details, Edit (only while Submitted), Cancel. Server validation on category, description, location. Municipality case inbox, status updates, internal notes, history (`CasesController`). |
| Missing | No generic CMS for static pages. No photo attachments on reports. |
| Tested | Task5 JS checks and historical E2E submission. Not re-run here. |
| Status | **IMPLEMENTED BUT NOT VERIFIED** for complaint content. Media attachments: **MISSING**. |

## 3. Database integration

| | |
| --- | --- |
| Required | SQL Server, EF Core, separate citizen and municipality databases, migrations. |
| Existing | `CitizenDbContext`, `MunicipalityDbContext`, migrations under each `Data/Migrations`, connection strings `CitizenConnection` / `MunicipalityConnection`. Reports, Cases, OutboxMessages, Identity tables, case notes and history. |
| Missing | No latitude/longitude columns. No payment records. |
| Tested | Apps and verification projects query SQL when configured. Not re-run in this session. |
| Status | **IMPLEMENTED BUT NOT VERIFIED**. |

## 4. MVC architecture

| | |
| --- | --- |
| Required | ASP.NET Core MVC, Razor, controllers, services, repositories. No separate SPA framework. |
| Existing | Both web projects are MVC. Services (`ReportService`, `CaseService`, `DashboardService`) and repositories. Shared contracts only in `Baladi.SharedContracts`. |
| Missing | None for the architectural constraint. |
| Tested | Solution has built successfully in prior sessions. This session’s build was blocked earlier by file locks / NuGet; not re-confirmed after the latest UI edits. |
| Status | **IMPLEMENTED BUT NOT VERIFIED** (this session). |

## 5. RabbitMQ integration

| | |
| --- | --- |
| Required | Async events between apps. No cross-database reads and no app-to-app HTTP for sync. |
| Existing | `RabbitMqPublisher`, `RabbitMqTopology`, `RabbitMqReliabilityTopology`, consumers for report created / details changed / cancelled / case status changed. Exchange and routing keys documented in `README.md`. |
| Missing | Nothing material for the core four message types. |
| Tested | Historical Task7A outbox-only and E2E smoke. Full Task7A lifecycle is documented as requiring both MVC apps stopped. Not re-run here. |
| Status | **IMPLEMENTED BUT NOT VERIFIED**. |

## 6. Moderation and complaint workflow

| | |
| --- | --- |
| Required | Status lifecycle from submission through review, assignment, progress, resolution, rejection, or cancellation. Department assignment. Staff-only internal notes. |
| Existing | `ReportStatus` enum. `CaseService` allowed transitions. Department stored on municipal cases (`DepartmentCatalog`, AI suggested department on citizen report). Notes and history on case details. Citizen edit/cancel only while Submitted (`ReportCitizenRules`). |
| Missing | No explicit “assign to a named staff member” workload field beyond department. No photo evidence in moderation. |
| Tested | Historical status-sync smoke. Not re-run here. |
| Status | **IMPLEMENTED BUT NOT VERIFIED**. |

## 7. Reliable messaging

| | |
| --- | --- |
| Required | Transactional outbox, retries, DLQ, idempotency, version checks, malformed-message handling, offline recovery. |
| Existing | Outbox tables and `OutboxPublisherService` in both apps. Per-routing-key retry queues in `RabbitMqReliabilityTopology`. `ReliableConsumer` checks content type, correlation, version. Task7A `OutboxChecks` / `LifecycleChecks`. Task7B offline SQL and `Verify-OfflineStartup.ps1`. README offline-report procedure. |
| Missing | Docker Compose file is not in the repo (broker is a manual `docker run`). |
| Tested | Historical Task7A `--outbox-only` PASS. Full broker lifecycle and a fresh offline drill were **not** executed in this session. |
| Status | **IMPLEMENTED BUT NOT VERIFIED**. |

## 8. User interactivity

| | |
| --- | --- |
| Required | Forms, filters, search, dashboards the user can operate. |
| Existing | Complaint forms, AI suggest button, dashboard date/department/category filters, Excel/PDF export links, client-side table search on complaints (recent UI). Citizen landing stats from `HomeLandingService`. |
| Missing | Interactive map. Language switcher. Payment checkout. |
| Tested | Not re-run in this session. |
| Status | **PARTIALLY IMPLEMENTED**. |

## 9. Real-time updates

| | |
| --- | --- |
| Required | SignalR so a status change in one session appears in another without a fake timer. |
| Existing | `ReportUpdatesHub` (`/hubs/reports`), `StaffCasesHub` (`/hubs/staff-cases`). `CitizenRealtimeNotifier`, `StaffRealtimeNotifier`. Clients `baladi-citizen-realtime.js`, `baladi-staff-realtime.js`. |
| Missing | Two-browser confirmation was not repeated in this session. Docs say automated smoke only checks HTTP refresh. |
| Tested | **Not verified** with two live browsers in this session. |
| Status | **IMPLEMENTED BUT NOT VERIFIED**. |

## 10. Analytics dashboard

| | |
| --- | --- |
| Required | KPIs, charts, filters, exports from the database. |
| Existing | `DashboardService`, `DashboardController` Index / ExportExcel / ExportPdf. Chart.js on `Views/Dashboard/Index.cshtml`. Filters applied to aggregates. |
| Missing | No separate analytics route; reports live on the dashboard. Location breakdown uses free-text locations, not administrative regions. |
| Tested | Historical smoke includes export endpoints. Not re-run here. |
| Status | **IMPLEMENTED BUT NOT VERIFIED**. |

## 11. Security

| | |
| --- | --- |
| Required | Identity, RBAC, CSRF on posts, server validation, secrets outside source, no card data. |
| Existing | Cookie auth, antiforgery on account and report posts, role checks, ownership checks, User Secrets for RabbitMQ, seed admin, and optional AI key. Passwords hashed by Identity. |
| Missing | No email confirmation gate. No password-reset tokens exposed in UI. Lockout is configured on citizen Identity options. |
| Tested | Not a fresh penetration pass. Authorization is enforced in controllers. |
| Status | **PARTIALLY IMPLEMENTED**. |

## 12. External API / AI

| | |
| --- | --- |
| Required | External classification API with a safe fallback when the key or network is unavailable. |
| Existing | `ComplaintClassificationService` calls an OpenAI-compatible endpoint when `AiClassification:ApiKey` is set; otherwise keyword fallback via `DepartmentCatalog`. `ComplaintAssistantController` `POST /api/complaint-assistant/suggest`. UI button on create form. |
| Missing | Live call with a real key was not executed in this session. |
| Tested | Historical smoke notes AI fallback. Not re-run here. |
| Status | **IMPLEMENTED BUT NOT VERIFIED**. |

## 13. Payment gateway or subscription

| | |
| --- | --- |
| Required | A real sandbox payment or subscription flow if the course requires it. No card numbers stored. |
| Existing | Sidebar label “Payments” on Municipality Desk is **not wired** to a controller (non-clickable span in `_BaladiSidebar.cshtml`). No payment tables, no gateway client, no webhook. |
| Missing | Entire feature. |
| Tested | N/A. |
| Status | **MISSING**. |

---

## Bonus requirements

| Item | Existing | Status |
| --- | --- | --- |
| Docker Compose | README uses `docker run` for `baladi-rabbitmq`. No `docker-compose.yml`. | **MISSING** |
| Transactional outbox | Both apps. Historical Task7A outbox checks. | **IMPLEMENTED BUT NOT VERIFIED** |
| Health checks | No `AddHealthChecks` / `MapHealthChecks` in `Program.cs`. | **MISSING** |
| Unit tests | Verification console projects (Task6, Task7A, Phase21) and a Node script (Task5). No xUnit/NUnit test project in the solution. | **PARTIALLY IMPLEMENTED** (integration-style harnesses, not a unit-test project) |

---

## Enhancements requested after the original platform (not original requirements)

| Enhancement | Status |
| --- | --- |
| Leaflet map, geocoding, lat/long persistence | **MISSING** (location is a text field only) |
| English / Arabic / French with RTL | **MISSING** (UI is English only) |
| Password reset and richer auth UX | **MISSING** (login/register exist) |
| Premium redesign and official logo | **PARTIALLY IMPLEMENTED** (Baladi CSS and landing views exist; running process may still serve an older build until restart; logo asset not yet applied) |

---

## What to do next (implementation order)

1. Payment sandbox (server-side, no PAN storage) plus remove the dead Payments nav item by giving it a real page.
2. ASP.NET Core health checks and a Compose file for RabbitMQ only.
3. Citizen and staff forgot-password using Identity tokens (development: show reset link when email delivery is not configured).
4. Map columns, Leaflet picker, staff map on case details.
5. Localization resources and language cookie for both apps.
6. Visual pass with the supplied logo after the above builds.

Do not treat this document as proof that the live sites currently match the latest Razor files. Citizen Portal process locks have blocked rebuilds in this environment; restart both apps after the next successful `dotnet build`.
