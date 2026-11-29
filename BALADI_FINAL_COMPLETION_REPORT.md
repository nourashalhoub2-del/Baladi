# Baladi final completion report

> Current team status is in `BALADI_TEAM_PROGRESS_UPDATE.md`. This report is the earlier check from 29 November 2026. It recorded 14 passing tests and was written before the Gemini model change and the assistant routing fix.

This report records what was verified on 29 November 2026. A feature is listed as complete only when the named test passed. The processes already listening on ports 5128 and 5292 are still the previous build.

## Tests

Command:

```
dotnet test Baladi.Tests\Baladi.Tests.csproj -p:BaladiBuildOut="C:\Users\Lenovo\Projects\Baladi\_buildcheck\testrun\\"
```

Result: **Passed 14, Failed 0, Skipped 0.**

Passed:

1. `Calendar_marks_available_booked_full_closed_blocked_and_past`
2. `Unknown_utility_reference_does_not_invent_a_balance`
3. `Configured_sandbox_bill_is_labelled_as_simulation`
4. `Ai_provider_failure_is_not_reported_as_a_successful_answer`
5. `Payment_event_names_match_verified_status` for Issued → InvoiceCreated
6. `Payment_event_names_match_verified_status` for Paid → PaymentSucceeded
7. `Payment_event_names_match_verified_status` for Declined → PaymentFailed
8. `Payment_event_names_match_verified_status` for Cancelled → PaymentCancelled
9. `Payment_event_names_match_verified_status` for Pending → PaymentInitiated
10. `Concurrent_bookings_allow_only_one_confirmation_for_capacity_one`
11. `Reschedule_keeps_the_original_slot_when_the_new_one_is_full`
12. `Duplicate_payment_events_do_not_duplicate_revenue`
13. `Sandbox_checkout_records_success_decline_and_cancel_without_trusting_the_browser`
14. `Publish_verified_sandbox_outcomes_to_the_payment_queue`

Not run:

- Stop Municipality Desk, publish a payment event, restart it, and consume. `taskkill /PID 22508 /F` returned “Access is denied”. PID 22508 was still listening on port 5292. Test 14 hosted `PaymentEventConsumer` in the test process instead. That is not a restart of the website.
- Genuine AI provider success. `AiClassification:ApiKey` is absent from both User Secret stores. The failure path in test 4 did run.
- Browser check of RTL, the calendar, the payment center, and the dashboards on this build. Ports 5128 (PID 22744) and 5292 still serve the previous binaries.

Build: Citizen Portal and Municipality Desk compiled with 0 warnings and 0 errors into `_buildcheck\testrun`. The default `bin` folders are locked by the two processes above, so a build into those folders was not used.

## What the tests proved

Appointment booking for a capacity of one confirms one request and rejects the other. Cancelling the confirmed appointment frees the slot. Rescheduling onto an occupied slot leaves the original time and status in place. Rescheduling onto a free slot moves the appointment, and a new booking can take the old time. The first concurrent run deadlocked under serializable isolation. The slot query now uses `UPDLOCK, HOLDLOCK`, and error 1205 is retried. The same test then passed.

Sandbox checkout records Paid, Declined, and Cancelled from the server action and writes the matching `PaymentEvent` names to the citizen outbox. Applying the same paid event twice, then a newer declined version, leaves one municipal row and does not count the declined row as revenue.

The RabbitMQ test published one paid event twice, one declined event, and one cancelled event to exchange `baladi.events` with routing key `citizen.payment.event`. The real `PaymentEventConsumer` wrote three `MunicipalPayments` rows. The paid amount stayed 18.00 USD. The probe rows were deleted. A later query for citizen `rabbit-probe-20261129` returned zero rows. The broker was the existing Docker container `baladi-rabbitmq`, which was started for this test. It was not accepting connections at the start of the session.

An HTTP 503 from the AI endpoint is stored as a failure. It is not reported as a model answer.

## Payment providers

| Category | Adapter | What it does |
| --- | --- | --- |
| Municipal fees | `SandboxMunicipalPaymentProvider` | Uses the fee saved by staff. Checkout is a labelled sandbox simulation. |
| Tax, electricity, water | `CatalogSandboxProvider` | Returns a bill only when `SandboxBills` contains that reference and category. Otherwise the mode is `unavailable` and the amount is null. |

There is no official Darayeb, electricity, or water API in this solution. Mode `live` is not used. No card number is collected. A sandbox result is not a settled provider bill.

`PaymentEvent` contract version is 1. The citizen outbox stores it beside the existing `CivicOperation` of kind `payment`. The desk upserts by payment id and ignores a version that is not newer, so the two messages do not add the same revenue twice.

## Appointments

`AppointmentCalendar.Describe` shows Available, Booked, Fully booked, Closed, Blocked, and Past for day, week, and month. `AppointmentSlots.Build` still decides whether a time may be booked. The desk transaction remains serializable. SignalR event `appointmentChanged` is sent to the citizen and staff hubs and the page script reloads when `#appointment-calendar` is present. That reload was not watched in a browser.

## Dashboards

Staff revenue is the sum of paid `MunicipalPayments`, grouped by category and currency. Declined and cancelled rows are counted separately. Today’s slot totals come from the calendar description for the first active office. The citizen dashboard lists that citizen’s own invoice rows. No fixed sample statistics were inserted.

## Localization

Arabic, English, and French resource files cover navigation, validation, identity errors, status badges, the assistant labels, and the calendar and payment screens. Those regions set `data-i18n="server"`, so the phrase list in `baladi-language.js` does not translate them again. The script remains for sentences that are still hardcoded English. Both layouts set `dir="rtl"`, Bootstrap RTL, and Noto Naskh Arabic when the UI culture is Arabic. Formatting culture stays `en`. RTL was not checked in a browser on this build.

## RabbitMQ catalogue

| Direction | Routing key | Queue |
| --- | --- | --- |
| Citizen → desk | `report.created`, `report.details.changed`, `report.cancelled` | `municipality.cases.queue` |
| Desk → citizen | `case.status.changed` | `citizen.updates.queue` |
| Desk → citizen | `municipality.content.published` | `citizen.content.queue` |
| Citizen → desk | `citizen.operation.submitted` | `municipality.operations.queue` |
| Desk → citizen | `municipality.operation.updated` | `citizen.operations.queue` |
| Citizen → desk | `citizen.payment.event` | `municipality.payments.queue` |

Exchange: `baladi.events`, topic. Retry and dead-letter queues are declared per routing key. Complaint delivery into `Cases` was not retested in this session and is not marked verified.

## Schema

Civic tables are still created by `CivicSchema` at startup, not by an EF snapshot. `Category` and `ProviderMode` are added in their own batches on `ServicePayments` and `MunicipalPayments`. The tests called `EnsureAsync` and then used those columns. The two databases remain separate.

## Integrations that still need external credentials

- `AiClassification:ApiKey` in User Secrets for both projects, if a real model answer is required. Without it, the assistant stays on the labelled fallback.
- An official tax, electricity, or water provider. None is connected. A sandbox bill can be added under `SandboxBills:Bills` with Category, Reference, Amount, and Currency. That remains a simulation.
- RabbitMQ must be running at `localhost:5672` with the username and password already stored in User Secrets. The password is not written here.

Set a model key without putting it in source:

```
dotnet user-secrets set "AiClassification:ApiKey" "<key>" --project Baladi.CitizenPortal
dotnet user-secrets set "AiClassification:ApiKey" "<key>" --project Baladi.MunicipalityDesk
```

## How to run the new build

The listeners on 5128 and 5292 have to be stopped before these commands can bind. Stopping them was denied in this session.

```
dotnet run --project Baladi.CitizenPortal --launch-profile http
dotnet run --project Baladi.MunicipalityDesk --launch-profile http
```

Citizen Portal: `http://localhost:5128`. Municipality Desk: `http://localhost:5292`.

## Demo path that matches the tests

1. Sign in as a citizen and open the appointment calendar. Choose an Available or Booked slot. The desk confirms it only when the serializable transaction finds remaining capacity.
2. Open Payments. Municipal fees show the staff-configured amount and the sandbox label. A tax, electricity, or water reference that is not in `SandboxBills` shows that no live provider is connected and does not invent a balance.
3. Complete sandbox checkout with simulate success, decline, or cancel. The status is stored on the server and the payment event is written to the outbox.
4. With RabbitMQ running, the desk payment consumer writes the same payment id once. A duplicate message does not add a second row or a second revenue amount.
5. The staff dashboard groups paid amounts by category and currency and counts today’s generated slots. Empty groups stay empty.
