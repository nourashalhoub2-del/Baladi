# Baladi — university submission checklist

## Before presentation day

- [ ] `git pull origin dev` (latest: messaging retry-queue fix + docs).
- [ ] SQL Server running; migrations applied (`README.md`).
- [ ] Docker: `docker start baladi-rabbitmq`; management UI http://localhost:15672.
- [ ] User Secrets on **both** apps: `RabbitMq:Password`, `RabbitMq:UserName`.
- [ ] MunicipalityDesk: `SeedAdmin:Email` + `SeedAdmin:Password` (local admin bootstrap).
- [ ] Optional CitizenPortal: `AiClassification:ApiKey` for cloud AI (fallback works without it).
- [ ] Two terminals: CitizenPortal `:5128`, MunicipalityDesk `:5292`.

## Automated checks (this environment)

```powershell
dotnet build Baladi.sln
dotnet run --project verification/Task6
dotnet run --project verification/Phase21
dotnet run --project verification/Task7A -- --outbox-only
powershell -ExecutionPolicy Bypass -File verification/E2E/Invoke-BaladiSmoke.ps1
```

Stop both MVC apps before running full `dotnet run --project verification/Task7A` (no flags) so isolated queues do not compete with production consumers.

## Live demo script

Follow [DEMO.md](DEMO.md). Confirm SignalR in a real browser (automated smoke tests HTTP refresh only).

## Artifacts to attach

| Artifact | Location |
| --- | --- |
| Architecture / features | [PLATFORM_FEATURES.md](PLATFORM_FEATURES.md) |
| Demo narrative | [DEMO.md](DEMO.md) |
| Setup | [README.md](../README.md) |
| Screenshots | [screenshots/](screenshots/) |
| E2E smoke | [verification/E2E/Invoke-BaladiSmoke.ps1](../verification/E2E/Invoke-BaladiSmoke.ps1) |

## Grading talking points

1. Dual database, no cross-app HTTP; RabbitMQ + transactional outbox.
2. Four business message types; retries, per-routing-key retry queues, DLQ.
3. Identity + RBAC; citizen ownership of reports.
4. AI assistive classification (optional API).
5. SignalR for live UI; dashboards and exports from SQL data.