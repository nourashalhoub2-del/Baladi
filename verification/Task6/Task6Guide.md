# Task 6 status and Outbox verification

The Task6 console verification project has been updated for the current Transactional Outbox implementation. It now compiles and passes **205 checks**. Application business logic, contracts, package references and schemas were not changed for this repair.

## Run the current checks

From the repository root:

```powershell
dotnet build Baladi.sln --no-restore
dotnet build verification/Task6/Task6.Verification.csproj --no-restore
dotnet run --project verification/Task6 --no-build
```

Use `dotnet restore verification/Task6/Task6.Verification.csproj` first on a fresh checkout without restored assets. No SQL Server, RabbitMQ or credentials are needed for this console suite. It does not create application processes or change existing records/queues.

## What changed

The old suite constructed CaseService with a publisher and expected PublishConfirmed. The application now takes a local MunicipalityDbContext and returns the saved case and MessageId; publication happens later through the outbox dispatcher.

The obsolete direct-publisher fake and synchronous publication assertions were removed. The suite now verifies:

- Every allowed and rejected status-transition pair.
- Required identifiers, enum/version validation, missing cases and stale forms.
- Successful status/version/timestamp state and the matching serialized CaseStatusChanged outbox payload.
- Matching result/envelope/payload MessageId, message type and routing key.
- A new event remains unpublished with zero attempts and no retry/error metadata.
- The service saves inside its status transaction and commits once.
- A lost conditional-update race or simulated update failure creates no event.
- Simulated outbox-save and pre-commit failures leave neither a committed update nor event; a subsequent retry creates exactly one event.
- Transactions are disposed on success and failure.
- Citizen status processing preserves the complaint, ignores duplicate/older events, accepts newer versions, rejects conflicting/invalid data and handles compare-and-swap races.

No IMessagePublisher fake is needed: the current CaseService does not publish directly.

## Verification-only transaction model

`VerificationDbContext.cs` derives from the application's MunicipalityDbContext, retaining EF's real model and change tracker for OutboxMessages. It overrides the database facade's transaction entry point and SaveChangesAsync to avoid database I/O. The repository stages a status copy while a transaction is active. The test transaction promotes that copy and staged events on commit or discards them on disposal/rollback.

These explicit doubles test how the **real CaseService** coordinates its collaborators. They simulate transaction semantics; they cannot prove SQL Server rollback, SQL constraints, real repository ExecuteUpdate concurrency or connection behavior. A simulated failure before commit is not an ambiguous real-world commit failure. No application services/repositories were changed to make these tests pass.

## Results after the repair

| Check | Executed result |
| --- | --- |
| Complete solution build | Passed, 0 warnings/errors |
| Standalone Task6 verification build | Passed, 0 warnings/errors |
| Task6 console suite | 205 passed |
| Task7A `--outbox-only` | 25 passed |
| Task7A `--policy-only` | 13 passed |
| Task7A `--lifecycle-only` | Both consumers and dispatchers stopped within ten seconds against unreachable synthetic infrastructure |
| Task7C architecture checks | 25 passed |
| Task5 submission JavaScript checks | Passed |
| Task7B offline web startup script | Both apps returned HTTP 200; started processes stopped |

No current executed verification failed. Results are also recorded in `verification/Task7C/results.json`. Live integration tests were not rerun in this repair.

## Manual verification still required

Follow the current [README](../../README.md) for approved migration setup and manual testing of:

1. Real SQL report/outbox and status/outbox atomic writes and rollback.
2. Normal report creation and reverse status synchronization.
3. RabbitMQ stopped before startup, local writes during the outage, pending rows surviving an app restart, and automatic recovery after broker restart.
4. Confirmed/routable publication markers, mandatory returns/nacks/lost confirmations and duplicate publication after a crash.
5. Live retry TTL/dead-letter transfer, concurrent SQL updates, overlapping dispatchers and in-flight shutdown.

Keep pending migrations unapplied until approval. Do not delete reports, cases, outbox records or queues as part of testing.

## Historical live evidence

`results.json` in this directory is the original Task6 live-run snapshot (28 checks). It was not overwritten and is not a new pass against the current outbox implementation. The old 179-check count and direct save-then-publish design are superseded by this guide and the current suite.

`Verify-RoundTrip.ps1` is the historical live script. It assumes specific local tools/infrastructure and immediate publication timing in parts of the flow, and it can stop/restart CitizenPortal. It was **not executed or modernized** in this repair. Review its timing, process ownership and prerequisites before reuse; use the current README manual steps for outbox verification. Older Task7A web-script references to its historical 28 checks do not establish a current integration pass.
