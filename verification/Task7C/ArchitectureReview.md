# Task 7C — Core architecture review

Review date: 22 November 2026 (Asia/Beirut). Scope: current working tree, Tasks 1–7B. No municipal features, production code changes, migrations, record deletion, queue purging, commits or pushes were performed.

Follow-up: the legacy Task6 verification failure below has been repaired in verification code only. Both the solution and standalone Task6 project now build with zero warnings/errors. Task6 passes 205 service checks with simulated transactions; current executed checks have no failures. Live infrastructure tests remain manual. The initial failure is retained below as review history, not a current unresolved bug.

## Architecture checks

“Source verified” means implementation/configuration was inspected, not that live infrastructure was exercised. Effective environment/User Secrets overrides and live databases were not accessible for certification.

| Requirement | Finding | Evidence / verification boundary |
| --- | --- | --- |
| Independent ASP.NET Core MVC applications | Source verified | Two Web SDK net8.0 projects, separate Program.cs/launch profiles and MVC endpoints; both independently returned HTTP 200 in offline startup checks |
| Separate SQL Server databases | Default configuration verified | CitizenConnection → BaladiCitizenDB; MunicipalityConnection → BaladiMunicipalityDB; separate local DbContexts/migrations. Live overrides and SQL catalog state not inspected |
| No direct inter-application HTTP | Source verified | No HTTP client in either app's C# source; neither MVC project references the other |
| No shared database | Source verified, deployment not certified | No shared entities/DbContext or cross-database queries. Matching ReportId is replicated business identity; operators must preserve separate connections |
| Shared message contracts | Verified | SharedContracts has ReportCreated, CaseStatusChanged and ReportStatus only |
| Layered architecture | Verified as logical folders | Controllers/Views → Services → Repositories → local EF. Outbox services use DbContext for transaction coordination; not a strict separate-assembly Clean Architecture |
| Dependency injection | Verified | Scoped business services/repositories/DbContexts, singleton RabbitMQ infrastructure, hosted workers and per-message scopes |
| Asynchronous two-way communication | Source verified; live round trip pending | ReportCreated flows citizen → municipality; CaseStatusChanged flows municipality → citizen; no request service publishes directly |
| Durable queues and persistent messages | Source verified | RabbitMqTopology declares durable work queues/exchange; reliability topology declares durable retry/DLQ queues; publisher and forwarding set Persistent=true. Live queue arguments were not inspected |
| Publisher confirmations | Source verified | Confirmation/tracking-enabled channels; mandatory publication awaited; failures throw. Live nack/unroutable/confirm tests not rerun |
| Manual acknowledgements | Source verified | autoAck=false, prefetch 1; ACK follows processing or confirmed forwarding. ACK errors do not get treated as a business failure |
| Retry mechanisms | Source and 13 policy checks verified | Three consumer retries, five-second quorum TTL; indefinite outbox retries capped at 300 seconds; five-second consumer reconnect loop |
| Dead-letter queues | Source verified; policy tests passed | Separate retained quorum DLQs; invalid/exhausted failures use confirmed mandatory forwarding. Live TTL/DLQ transfer not rerun |
| Idempotent consumers | 25 outbox/model/service checks include verification | ReportId uniqueness/data comparison for case creation; Version/status/timestamp comparison for status events. Tests use in-memory repositories, not live SQL races |
| Status versioning/concurrency | Source and selected service tests verified | Legal transition checks, conditional expected-Version municipal UPDATE, conditional citizen UPDATE, duplicate/outdated/conflict handling. Full SQL two-request race remains manual |
| Transactional Outbox | Source/model verified | Report and event share one EF SaveChanges transaction; municipal conditional UPDATE and event INSERT share explicit transaction; filtered pending index, retry metadata, stable IDs and stored JSON. SQL rollback/crash/dispatcher overlap remain manual |
| Secure local credential configuration | Configuration pattern verified | Distinct UserSecretsId, password absent from repository appsettings, required RabbitMQ password validation. Actual local credential contents/validity and Git history were not audited |
| Graceful shutdown/recovery | Partly executed | Both real consumers and both dispatchers completed StopAsync against unreachable synthetic endpoints within ten seconds; async infrastructure disposal inspected. Both apps start without broker. Live recovery/in-flight shutdown remains manual |

All seven common messaging implementations were checked for equivalent behavior between applications after namespace/DbContext normalization.

## Build results actually executed

- `dotnet build Baladi.sln --no-restore`: passed, 0 warnings, 0 errors, all three solution projects built.
- `dotnet build verification/Task6/Task6.Verification.csproj --no-restore`: now passes, 0 warnings/errors after the verification-only Outbox API update. Initially failed with CS0535 on the obsolete Publisher fake; its old CaseService constructor and PublishConfirmed assumptions were also removed. The project remains outside the application solution and is run explicitly.
- SDK observed: 8.0.100; bundled NuGet: 6.8.0.122. Existing restored packages were used. A clean network restore was not executed.

## Tests actually executed

| Command / check | Outcome | What it proves |
| --- | --- | --- |
| `dotnet run --project verification/Task6 --no-build` | 205 passed after repair | All transition pairs, validation/concurrency handling, pending outbox payload/envelope metadata, transaction/save/commit coordination through verification-only doubles, and citizen duplicate/stale/conflict processing. Not real SQL rollback or RabbitMQ publication |
| `node verification/Task7C/architecture-checks.cjs` | 25 passed | Source/configuration separation, DI registration, no direct HTTP client, no stored settings password, no auto-migration, equivalent messaging implementation |
| `dotnet run --project verification/Task7A --no-restore -- --outbox-only` | 25 passed | Both EF outbox models, generated additive migration SQL and constraints, due-message SQL translation, duplicate/outdated consumers, submission replay, invalid transition/stale version stage no outbox insert |
| Same project, `--policy-only` | 13 passed | Retry bounds/classification, metadata/identifier preservation, malformed retry header behavior, consistent consumer policies |
| Same project, `--lifecycle-only` | Passed for both apps | Actual consumer/outbox worker cancellation completes with unreachable synthetic SQL/broker; no live data or credentials used |
| `node verification/Task5/report-create.test.cjs` | Passed | Simulated browser-form validation, submission guard, page-cache restoration, no-jQuery fallback; not a real browser test |
| `./verification/Task7B/Verify-OfflineStartup.ps1` | Two HTTP 200 results | Real web processes serve home pages with unreachable broker and SQL endpoints. Does not prove local database writes. Finally blocks stopped the owned processes |
| EF model-change check for each context | Passed for both | Migration snapshots match current models; does not prove migration application |
| `dotnet test Baladi.sln --no-build --no-restore` | Exit 0, no test run output | No Microsoft.NET.Test.Sdk test projects are in the solution. Do not count this as a unit-test suite pass |

New lifecycle checks reuse the existing verification project. Architecture checks use built-in Node.js modules. No external dependencies or projects were added.

## Attempts blocked by the environment

An invocation that reached the existing broker verification harness stopped while reading local User Secrets with UnauthorizedAccessException, before it could establish broker test results. A read-only Docker image inspection was also denied access to Docker configuration/engine. No broker test was counted as passed, and no credentials were printed. No attempt was made to bypass these restrictions or apply migrations.

The earlier Task6/Task7A/Task7B result files are historical; this review does not treat them as newly executed live tests. The offline-startup result file was refreshed by its current run.

## Tests still requiring manual verification

Follow the current README manual procedure after configuration checks and approval/application of pending migrations:

1. Real report creation and reverse status synchronization using both SQL databases.
2. Broker stopped before web startup: local report/status plus pending outbox event saved together.
3. Restart app while broker remains offline; verify durable pending MessageId survives.
4. Broker restart: automatic reconnect, original-payload publication, consumer state and published markers.
5. Crash after publish/before marker commit: republish same event and prove no duplicate business effect.
6. SQL rollback when municipal status UPDATE succeeds but event save/commit does not.
7. Concurrent stale status submissions and overlapping dispatchers from two processes.
8. Live publisher returns/nacks/lost confirms; forwarding failures must not ACK the original.
9. Actual retry TTL intervals, exhaustion, permanent-failure DLQ retention and requeued inspection.
10. Ctrl+C during active delivery/publication and recovery after abrupt termination.
11. Effective database connection separation, migration history, broker version/queue arguments, and private credential validity.

## Remaining bugs and reliability limitations

| Finding | Impact | Status |
| --- | --- | --- |
| Legacy Task6 verification compatibility | Initial compile failure reproduced; now fixed without application changes | Resolved in follow-up: current constructor/result/outbox assertions, no direct publisher fake, 205 passing service checks. Old live success JSON remains historical |
| No authentication or authorization policy on citizen/municipal endpoints | Anyone with network access can view reports/change municipal status; UseAuthorization alone does not restrict access | Source finding. Production access-control work remains |
| Status event timestamps depend on wall-clock UTC monotonicity | If the municipality clock moves backwards, a legitimate higher Version can fail the citizen timestamp check and enter DLQ | Code-derived scenario, not reproduced with a changed clock. See CaseService.UpdateStatusAsync and ReportStatusService.ProcessAsync |
| At-least-once publication/ACK crash windows | Redelivery or duplicate forwarding can happen | Expected design limitation; current business consumers are idempotent, not exactly-once |
| Serialized outbox dispatch holds a SQL transaction over broker I/O | Throughput/lock duration limited; sustained fresh events can delay older retries | Prototype tradeoff; no load/soak test performed |
| No end-to-end completion marker | PublishedAtUtc proves broker acceptance, while consumer processing might later fail into DLQ | Expected eventual-consistency boundary; user messages accurately say synchronization pending |
| No cleanup, DLQ repair/replay UI, alerts or reconciliation | Retained rows/failures accumulate; permanent publication/configuration faults need an operator | Operational work remains; no records/messages removed |
| Single local broker and local SQL deployment | No infrastructure failover or disaster-recovery proof | Deployment limitation. Durable queues/named volume do not protect against lost storage |
| Environment overrides can defeat intended separation | Both connection keys could accidentally target one database | Defaults verified; no runtime guard enforces distinct databases |
| Prototype local security settings | User Secrets is outside Git but unencrypted; AMQP lacks TLS by default and local SQL trusts the server certificate | Suitable only for the documented local setup; not a completed production-security design |
| Cancellation is not a universal shutdown deadline | Consumer gate/channel-close/disposal waits can outlast normal shutdown expectations during severe stalls | Code-review limitation; isolated cancellation passed, active live broker shutdown not tested |
| Some historical scripts assume direct publishing/timing and local tool/secret locations | They may fail or misreport behavior under the outbox architecture or on another machine | Current README identifies supported commands and does not depend on machine-specific paths |

Current application code was left unchanged, including during the Task6 repair. No evidence from the executed checks establishes a new normal-path application failure; the listed unexecuted failure scenarios must not be described as reproduced failures. Current executed checks have no failures; manual/live tests remain unverified.

## Professor requirements

The original professor assignment/rubric was not found in this repository. This review can assess the supplied Task7C checklist and the explicitly mentioned message-count suggestion, not certify unspecified academic deliverables.

| Item | Completion |
| --- | --- |
| Two independent MVC apps with separate databases, logical layers and DI | Implemented in source; default separation verified |
| Shared contracts and asynchronous two-way RabbitMQ | Implemented with two business message types |
| Reliability, versioning and transactional outbox mechanisms | Implemented; live fault-injection coverage remains incomplete |
| Suggested minimum of four business message types | **Unfinished: 2/4. At least two additional business message types are deferred to the next phase** |
| Portable setup, message catalogue, testing and limitations documentation | Added in README and this report |
| Complete live end-to-end/fault demonstration | Not rerun/certified in Task7C |
| Other professor-specific requirements | Unknown until the original rubric is available |

Retry/DLQ infrastructure, queue counts, enum statuses and outbox records do not add business message types. CaseAssigned and CitizenFeedbackSubmitted are possible future examples only; no contracts or municipal features for them were implemented.

All application/test processes started for this review have finished or were stopped. Existing Docker/SQL services and unrelated processes were left alone.
