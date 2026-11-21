# Task 7A consumer reliability guide

Both Baladi consumers now isolate failed messages instead of stopping a web application or discarding its delivery. A valid message is processed normally. A temporary failure gets up to three delayed retries after the initial attempt. A permanent failure, or a temporary failure that exhausts those retries, is retained in a dead-letter queue for inspection.

The applications keep .NET 8, EF Core 8, RabbitMQ.Client 7.2.0, their existing ports, separate databases, contracts, services, and version checks. No database schema changes, broker policies, queue migrations, new package dependencies, or Outbox were introduced. The existing work queues were not deleted, purged, or given new arguments.

## Why the old handling was unsafe

The previous MunicipalityDesk consumer rejected invalid messages with `requeue: false` without a dead-letter destination, so RabbitMQ discarded those deliveries. After repeated processing failures, it also called `StopApplication`.

The previous CitizenPortal consumer retained a failed delivery but called `StopApplication`. Restarting delivered the same poison message again and could stop the app repeatedly. Both consumers performed retry delays inside the delivery handler, holding their prefetch slot while later messages waited.

The replacement consumers do not call `StopApplication` for message failures. They publish the failed delivery to a retry queue or DLQ, wait for broker confirmation, then acknowledge the original. That frees the work queue to deliver the next valid message. Delays happen in RabbitMQ rather than in the processing callback.

## Topology and compatibility

| Object | Purpose |
| --- | --- |
| `baladi.events` | Existing topic exchange for normal report and status events. |
| `municipality.cases.queue` | Existing durable classic work queue for `report.created`. Arguments remain unchanged. |
| `citizen.updates.queue` | Existing durable classic work queue for `case.status.changed`. Arguments remain unchanged. |
| `baladi.events.retry` | New durable direct exchange for failed deliveries awaiting retry. |
| `municipality.cases.retry.queue` | New durable quorum queue; waits five seconds, then returns the delivery to `report.created` on `baladi.events`. |
| `citizen.updates.retry.queue` | New durable quorum queue; waits five seconds, then returns the delivery to `case.status.changed` on `baladi.events`. |
| `baladi.events.deadletter` | New durable direct exchange for permanent or exhausted failures. |
| `municipality.cases.dlq` | New durable quorum queue retaining failed report-created deliveries. |
| `citizen.updates.dlq` | New durable quorum queue retaining failed status-change deliveries. |

Both applications declare the same topology. Exchange names derive from the configured event exchange and queue names derive from the configured work queue, so isolated tests can use a separate prefix without changing production settings. The verification harness compares the two implementations to detect drift.

Only the new retry queues receive these arguments:

```text
x-queue-type                 quorum
x-message-ttl                5000
x-dead-letter-exchange       baladi.events
x-dead-letter-routing-key    report.created OR case.status.changed
x-dead-letter-strategy       at-least-once
x-overflow                   reject-publish
```

The new DLQs use `x-queue-type: quorum` and have no expiry, replay binding, or application consumer. Quorum retry queues use at-least-once dead-letter transfer so the broker retains an expired delivery until its destination accepts it. These settings are supported by the current broker and require no policy changes. See the [RabbitMQ quorum queue documentation](https://www.rabbitmq.com/docs/quorum-queues#dead-lettering).

Durability depends on retaining RabbitMQ storage. A single-node Docker broker does not provide protection against losing that node's stored data merely because these new queues are quorum queues.

## Failure classification

| Outcome | Action |
| --- | --- |
| New municipal case or applied status | Acknowledge after database processing succeeds. |
| Valid duplicate report or status | Verify saved state, then acknowledge without overwriting it. |
| Outdated valid status | Acknowledge without overwriting newer state. Logged separately as Outdated. |
| Malformed JSON or missing required JSON properties | Forward immediately to the appropriate DLQ. |
| Invalid enum, identifier mismatch, conflicting report data or same-version status data | Forward immediately to DLQ. |
| Unknown citizen ReportId | Forward immediately to DLQ; never create a citizen report. |
| Invalid retry metadata | Forward to DLQ instead of resetting retries indefinitely. |
| SQL connection/processing problem, timeout, or concurrency exhaustion | Delayed retry, then DLQ after exhaustion. |
| SQL constraint/data violations such as duplicate-key or invalid field data | Permanent failure to DLQ if not already resolved by business duplicate detection. |
| Unexpected processing error | Bounded retry, then DLQ; never discard silently. |

The existing business services still verify original case data and enforce status versions. `ReportStatusService.ProcessAsync` now returns Applied, Duplicate, or Outdated explicitly. Its existing boolean `ApplyAsync` remains available for compatibility.

## Retry sequence

For a temporary failure, the sequence is:

```text
Initial processing attempt      retry count 0
First retry after about 5 sec   retry count 1
Second retry after about 5 sec  retry count 2
Third retry after about 5 sec   retry count 3
Still failing                  retain in DLQ with retry count 3
```

There are at most four processing attempts per retry chain. Actual intervals also include database processing time and broker scheduling. The application does not sleep five seconds while holding a successfully forwarded message. RabbitMQ's retry queue TTL provides the delay and its dead-letter routing returns the message to the normal work queue.

The numeric `x-baladi-retry-count` header survives publication and application restarts. Broker `x-death` history for the matching retry queue is also checked so a missing application count does not reset a known retry history. Counts are bounded before incrementing.

Retries keep the exact payload bytes, MessageId, ReportId in the payload, AMQP correlation identifier, content properties, and custom headers. The forward is persistent even if the original sender used a nonpersistent delivery. An original per-message expiration is moved into diagnostic metadata so it cannot erase the failure or bypass the retry delay. The original AMQP UserId is also retained as metadata instead of falsely impersonating that user during forwarding.

## Forwarding and acknowledgements

Each consumer session uses two dedicated channels on the existing reused connection: a manual-ack consumer channel and a publisher-confirm channel for forwarding. Both message dispatch and prefetch are 1. A semaphore prevents the delivery callback and session cleanup from operating on channels concurrently.

The safe sequence is:

1. Process the event or identify its failure.
2. For failure, publish the original bytes to the retry exchange or dead-letter exchange with `mandatory: true` and tracked publisher confirmations.
3. Wait for confirmation. Unroutable returns, negative confirmations, and timeouts are failures.
4. Acknowledge the original delivery only after that confirmed handoff.

A failed forward leaves the original unacknowledged. The consumer closes its channels, which returns the original delivery to the work queue, waits five seconds, and opens a new session. The web application stays running. Intake for that direction can pause while the broker or forwarding destination is unavailable; the original is retained rather than discarded.

There is still an unavoidable duplicate window if forwarding succeeds but the original acknowledgement is lost. Existing report idempotency and status version checks make repeated business processing safe; a duplicate DLQ copy is also possible. This is at-least-once handling, not exactly-once delivery.

Normal cancellation leaves unfinished deliveries unacknowledged. Session shutdown cancels processing and joins the handler before closing channels. Temporary connection failures use the existing automatic connection recovery and the consumer session restart loop. A connection is not created for every message.

Initial application startup still uses the existing bounded topology initialization procedure. Invalid credentials or an unavailable broker can prevent startup; individual message failures after startup no longer stop the web host.

## Dead-letter diagnostics and privacy

Every failure forward includes:

| Header | Meaning |
| --- | --- |
| `x-baladi-retry-count` | Number of delayed retries scheduled for this chain. |
| `x-baladi-original-exchange` | Original exchange name. |
| `x-baladi-original-routing-key` | Original event routing key. |
| `x-baladi-failure-reason` | Safe reason code, such as MalformedJsonOrMissingProperties or ProcessingTimeout. |
| `x-baladi-failure-type` | Exception class name, without its raw message or stack trace. |
| `x-baladi-failed-at-utc` | Time of the latest failed processing attempt. |
| `x-baladi-retries-exhausted` | Whether a temporary failure used all three retries. |
| `x-baladi-original-expiration` | Original expiry value, when supplied. |
| `x-baladi-original-user-id` | Original AMQP UserId, when supplied. |

Consumer logs contain identifiers, reason codes, retry counts, and outcomes. They do not log report bodies, passwords, raw SQL errors, or raw JSON exception excerpts. Payloads are retained in the DLQ because they are needed to investigate the failure; inspect real citizen content only when necessary.

No application consumes or replays DLQs automatically. Retaining a message does not fix its data or replay it. Outbox recovery and the original database-save-before-publish gap remain outside Task 7A and belong to Task 7B.

## Created and modified files

Paths are relative to the solution directory. No project references, package versions, ports, database models, migrations, service registrations, or application settings were changed for Task 7A.

| File | Change and important methods |
| --- | --- |
| `Baladi.CitizenPortal/Messaging/ReliableConsumer.cs` | New generic hosted consumer. `ExecuteAsync` restarts failed sessions without stopping the host. `RunSessionAsync` owns channels, prefetch, cancellation, and callback serialization. `HandleAsync` processes one delivery or forwards its failure before acknowledging. `ValidateEnvelope` checks AMQP metadata against the JSON identity. |
| `Baladi.MunicipalityDesk/Messaging/ReliableConsumer.cs` | Same new reliability implementation in the municipality namespace, preserving the existing separate-app infrastructure convention. |
| `Baladi.CitizenPortal/Messaging/ConsumerFailurePolicy.cs` | New policy. `IsPermanent` classifies failures; `Reason` produces safe diagnostic codes; `ReadRetryCount` reads bounded application/broker counts; `ForwardProperties` copies message metadata and adds diagnostics. |
| `Baladi.MunicipalityDesk/Messaging/ConsumerFailurePolicy.cs` | Matching policy for the other app. |
| `Baladi.CitizenPortal/Messaging/RabbitMqReliabilityTopology.cs` | New naming helpers and `DeclareAsync` for both retry queues, both DLQs, exchanges, and bindings. Existing work queues are not modified here. |
| `Baladi.MunicipalityDesk/Messaging/RabbitMqReliabilityTopology.cs` | Matching topology definitions for MunicipalityDesk. |
| `Baladi.CitizenPortal/Messaging/CaseStatusChangedConsumer.cs` | Replaces the former stop-on-failure implementation with a small typed adapter over `ReliableConsumer`. Resolves the scoped status service and returns its explicit outcome. |
| `Baladi.MunicipalityDesk/Messaging/ReportCreatedConsumer.cs` | Replaces the former discard/stop implementation with the same reliability mechanism. Resolves the existing scoped case service and identifies Created versus Duplicate. |
| `Baladi.CitizenPortal/Messaging/RabbitMqTopology.cs` | Calls the new topology declaration after the existing declarations; recreates its initialization channel when it is no longer open. |
| `Baladi.MunicipalityDesk/Messaging/RabbitMqTopology.cs` | Same topology integration and initialization-channel check. |
| `Baladi.CitizenPortal/Messaging/RabbitMqInitializationService.cs` | Updates the startup log to describe all exchanges, queues, and bindings. Existing startup retry behavior remains. |
| `Baladi.MunicipalityDesk/Messaging/RabbitMqInitializationService.cs` | Matching startup log update. |
| `Baladi.CitizenPortal/Services/StatusProcessingResult.cs` | New enum distinguishing Applied, Duplicate, and Outdated. |
| `Baladi.CitizenPortal/Services/IReportStatusService.cs` | Adds `ProcessAsync` returning that enum and preserves `ApplyAsync`. |
| `Baladi.CitizenPortal/Services/ReportStatusService.cs` | Returns explicit processing outcomes from the existing validation, version, and compare-and-swap logic. `ApplyAsync` delegates to the richer method. Original concurrency protections remain unchanged. |
| `verification/Task7A/Task7A.Verification.csproj` | New .NET 8 console harness referencing the apps for tests; neither app references the other. Uses existing dependencies. |
| `verification/Task7A/Repositories.cs` | In-memory verification repositories and FaultPlan. They simulate repository timeouts without stopping SQL Server or changing any databases. Actual consumer and business service classes are exercised. |
| `verification/Task7A/Program.cs` | Policy checks and isolated real-broker tests. Verifies TTL retries, quarantine, payload/header preservation, duplicate/version behavior, unroutable forwarding retention, privacy, and reconnection. Stops its consumers and connections in cleanup. |
| `verification/Task7A/Verify-WebApps.ps1` | Starts the actual apps on ports 5128/5292, sends synthetic malformed messages, checks DLQs and HTTP health, runs the existing round-trip script, then stops all app instances it started, including the nested citizen restart. It refuses occupied ports or unrelated work backlog. |
| `verification/Task7A/broker-results.json` | Recorded successful broker checks, isolated topology prefix, and retained synthetic failure identifiers. Contains no credentials or complaint payloads. |
| `verification/Task7A/web-results.json` | Recorded successful web-app checks, round-trip test identifiers, and process-cleanup outcome. |
| `verification/Task7A/Task7AGuide.md` | This implementation explanation and manual verification procedure. |
| `verification/Task6/Task6Guide.md` | Adds a notice that Task 7A supersedes the old consumer shutdown limitation. Historical Task 6 results remain intact. |

## Build and test results

The entire solution builds with zero warnings and zero errors. All 179 existing Task 6 service checks still pass. The isolated real-broker harness passed 64 checks, including its 13 policy checks. Its repositories are synthetic in-memory substitutes; no SQL outage or unrelated database modification was used to simulate temporary failures.

The real web-app test sends malformed messages in both directions, checks their correct DLQs and HTTP 200 responses, and then runs all 28 Task 6 round-trip checks on a new labelled development report. Those checks cover valid communication after invalid messages, status concurrency, duplicate and outdated deliveries, offline citizen synchronization, and preservation of all pre-existing database rows.

An initial wrapper assertion used lagging management statistics for an empty-queue check. The immediate broker counts and consumer logs showed correct processing. The wrapper now uses `rabbitmqctl` for that final assertion. Its initial labelled report and malformed samples were retained, and rerunning creates another labelled report and samples rather than deleting or replacing them. Exact successful wrapper results are in `web-results.json`.

Synthetic isolated DLQs retain six report-created failures and seven status-change failures from the successful broker run. Their exchange/queue prefix is in `broker-results.json`. The normal Baladi DLQs also retain the malformed samples from web-app verification. No queues or records were deleted or purged, and no dead-letter samples were replayed as business events.

## Exact manual verification

### Build and start

Stop prior development app instances before building so Windows releases their binaries. From the solution directory:

```powershell
& 'C:\Program Files\dotnet\dotnet.exe' build .\Baladi.sln
```

Keep SQL Server and the existing RabbitMQ container running. Start each app in a separate PowerShell terminal:

```powershell
& 'C:\Program Files\dotnet\dotnet.exe' run --project .\Baladi.CitizenPortal --launch-profile http
```

```powershell
& 'C:\Program Files\dotnet\dotnet.exe' run --project .\Baladi.MunicipalityDesk --launch-profile http
```

Use the existing User Secrets. Do not paste a password into source code or a test message. Ports remain 5128 and 5292.

### Normal two-way communication

1. Open `http://localhost:5128/Reports/Create`. Submit an Other report labelled `Task 7A manual synthetic test` with a synthetic location. Record its ReportId and CaseNumber.
2. Open `http://localhost:5292/Cases`, refresh, and find that case. Its status should be Submitted, version 0.
3. Choose Update Status, select Under Review, and save. MunicipalityDesk should show version 1 and its queued-for-synchronization message.
4. Refresh CitizenPortal Details. It should show Under Review and version 1 with the same update time.
5. Verify MunicipalityDesk's confirmed publication log and CitizenPortal's `Acknowledged CaseStatusChanged` log with Result Applied.

### Malformed messages and continued operation

1. Open `http://localhost:15672` and sign in privately with the configured development account.
2. Under Exchanges, open `baladi.events` and use Publish message. Set routing key `report.created`, payload `{`, content type `application/json`, type `ReportCreated`, and persistent delivery mode 2. Supply newly generated synthetic GUIDs for MessageId and CorrelationId if using those property fields.
3. Under Queues and Streams, open `municipality.cases.dlq`. Its ready count should increase by one; the work queue should drain. The municipality log should show a confirmed DLQ forward with retry count 0 and reason MalformedJsonOrMissingProperties.
4. Repeat with routing key `case.status.changed`, type `CaseStatusChanged`, fresh GUIDs, and payload `{`. This failure belongs in `citizen.updates.dlq`.
5. Open both `http://localhost:5128/Reports` and `http://localhost:5292/Cases`. Both should still respond normally.
6. Submit another valid synthetic report and change it to Under Review. Verify that the valid report and status update arrive after the malformed messages. Invalid messages must not stop either consumer.

### Inspect dead-letter messages safely

Open the correct DLQ, expand Get messages, and choose the requeue-enabled acknowledgement mode (`ack_requeue_true`). Inspect a small number of messages. Read their body, MessageId, CorrelationId, original routing key, retry count, reason, and UTC failure time. Requeue mode keeps the failed messages in the DLQ. Do not choose an option that removes/acknowledges them, and do not press Purge or Delete.

The DLQs should have no application consumers. Inspection is a diagnostic read with requeue, not an automatic replay. Fixing or replaying a failed business event is a separate operator decision and is not implemented in Task 7A.

### Temporary failure and bounded retries

Run the isolated verification harness from the solution directory:

```powershell
& 'C:\Program Files\dotnet\dotnet.exe' run --project .\verification\Task7A\Task7A.Verification.csproj
```

It prints a unique `baladi.verification.task7a...` exchange/queue prefix. Filter the management dashboard by that prefix while it runs. It uses the real consumer classes, real business services, real broker TTL queues and confirmations, and in-memory repositories that throw controlled timeouts. SQL Server and all existing database records remain untouched.

For each direction, one synthetic report fails its first two processing attempts and then succeeds. Another fails all attempts and reaches its isolated DLQ after initial processing plus three delayed retries. Inspect that failure with requeue enabled: retry count should be 3, retries exhausted true, and the original identifiers and payload retained. The harness also tests unknown report IDs, envelope conflicts, same-version conflicts, missing properties, and invalid retry metadata.

The harness temporarily unbinds only its own isolated retry destination to prove that a failed forward leaves the original in the work queue. It restores that binding and verifies resumed processing. It then closes only its own test connection through the broker management API and verifies automatic recovery. It never changes production bindings or broker policies. All test consumers and connections stop when the harness finishes; synthetic queues and failures are retained for inspection.

For fast checks without RabbitMQ or SQL access:

```powershell
& 'C:\Program Files\dotnet\dotnet.exe' run --project .\verification\Task7A\Task7A.Verification.csproj -- --policy-only
```

### Duplicate and outdated events

The isolated harness sends the same ReportCreated twice after advancing the synthetic municipal case. Its status/version must remain unchanged. It also sends an exact duplicate status and an older version after version 3; the citizen state must remain at version 3. Conflicting same-version data goes to DLQ.

For a database-backed test, stop the apps you started manually with Ctrl+C, then run:

```powershell
& .\verification\Task7A\Verify-WebApps.ps1
```

This wrapper starts its own apps, sends malformed messages, creates one new labelled development report, and runs all 28 live round-trip checks, including actual concurrent edits, duplicate/outdated status messages, SQL comparisons, and offline citizen delivery. It preserves test data and stops every application it started in a finally block. Run it with empty work queues and no unrelated application consumers; it refuses to take over occupied ports.

### Queue and process checks

Use immediate broker counts when checking a recent acknowledgement; dashboard statistics may lag:

```powershell
& 'C:\Program Files\Docker\Docker\resources\bin\docker.exe' exec baladi-rabbitmq rabbitmqctl list_queues name consumers messages_ready messages_unacknowledged
```

After processing, both work queues and retry queues should be empty. DLQs retain synthetic failures. When both apps are stopped, work queue consumer counts should be zero. Zero consumers after cleanup is expected and does not mean RabbitMQ lost the queues.

Stop manually launched apps with Ctrl+C in their terminals. Check for leftover application processes and listening ports:

```powershell
Get-Process -Name Baladi.CitizenPortal,Baladi.MunicipalityDesk -ErrorAction SilentlyContinue
Get-NetTCPConnection -State Listen -LocalPort 5128,5292 -ErrorAction SilentlyContinue
```

No output means no matching application processes or listeners remain. Leave RabbitMQ and SQL Server running.

## Short presentation explanation

A retry queue is a waiting room for a temporary failure. A dead-letter queue is a retained investigation area for a message the consumer cannot safely process. The consumer confirms that RabbitMQ accepted the new copy before removing the original delivery. This prevents a failed forwarding operation from silently losing the message.

The same business event may still be delivered more than once, so ReportId uniqueness and status versions remain essential. MessageId identifies the event publication; Version identifies the report's newer state. These checks prevent duplicate municipal cases and prevent old status events from overwriting newer citizen data. Task 7A improves receiving-side reliability; Task 7B will address durable publication after a database save.
