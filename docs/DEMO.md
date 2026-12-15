# Baladi — 3–5 minute live demonstration

Use two browser windows (citizen + staff), RabbitMQ running, and both apps on Development profiles. Recommended order:

## Prerequisites (before the audience arrives)

1. Start SQL Server and apply migrations (see root `README.md`).
2. Start RabbitMQ (`baladi-rabbitmq` container).
3. Terminal A: `dotnet run --project Baladi.CitizenPortal --launch-profile http` → http://localhost:5128
4. Terminal B: `dotnet run --project Baladi.MunicipalityDesk --launch-profile http` → http://localhost:5292 (Dashboard is default landing).
5. Optional AI: `dotnet user-secrets set "AiClassification:ApiKey" "<OPENAI_COMPATIBLE_KEY>" --project Baladi.CitizenPortal`

## Script (~4 minutes)

| Step | Who | Action | What to point out |
| --- | --- | --- | --- |
| 1 | Citizen | Register/sign in → **Reports** → **New report** | Baladi theme, responsive form |
| 2 | Citizen | Enter a realistic description (e.g. pothole on Main St). Click **Get AI suggestions** | Category + department suggestions; user can accept or change before submit |
| 3 | Citizen | Submit report | Success message; report appears in list with **Submitted** badge |
| 4 | Staff | Sign in to Municipality Desk (seeded admin) | Dashboard KPI cards load from database |
| 5 | Staff | Open **Incoming Cases** | New case appears (RabbitMQ `ReportCreated`; no manual refresh if SignalR connected) |
| 6 | Staff | Open case → set status **Under Review** or **In Progress** | Conditional update + outbox event |
| 7 | Citizen | Keep **My reports** open | Status badge updates via SignalR; toast notification |
| 8 | Staff | Return to **Dashboard** | Counts/charts reflect the status change (refresh filter or reload once if needed) |
| 9 | Staff | Dashboard → **Export Excel** / **Export PDF** | Filtered data in spreadsheet/PDF |
| 10 | Both | Optional: citizen edits/cancels while **Submitted** | `ReportDetailsChanged` / `ReportCancelled` sync to desk |

## Closing talking points

- Two isolated databases; sync only through RabbitMQ and transactional outbox.
- Four business message types; retries, DLQ, and idempotent consumers.
- Identity separation: citizens vs staff roles; citizens only see owned reports.
- AI is assistive only; rule-based fallback when API key is absent.

## If something fails live

- **No new case on desk:** check RabbitMQ management UI and Citizen outbox `PublishedAtUtc`.
- **No live status on citizen:** verify citizen is signed in (hub uses user id group); check browser console for SignalR.
- **AI panel shows fallback only:** expected without `AiClassification:ApiKey`; rule-based mapping still works.