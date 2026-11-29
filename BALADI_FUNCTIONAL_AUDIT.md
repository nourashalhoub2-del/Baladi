# Baladi functional audit

> Current team status is in `BALADI_TEAM_PROGRESS_UPDATE.md`. This audit is the earlier check from 29 November 2026, before the Gemini model change, assistant Markdown work, and the GET/POST assistant fix. It recorded 14 passing tests.

Statuses mean what was verified in the code and in the running sites, not what a class name suggests.

## Accounts and roles — IMPLEMENTED BUT NOT VERIFIED

Separate Identity stores exist for citizens and staff. Roles are Admin, Manager, and Staff. Password rules require eight characters with upper, lower, and a digit. Password reset and email confirmation are not implemented. This session did not repeat a full login test.

## Complaints, moderation, and RabbitMQ — IMPLEMENTED BUT NOT VERIFIED

Citizen reports are stored in BaladiCitizenDB and published with the transactional outbox (`report.created`, `report.details.changed`, `report.cancelled`) to `municipality.cases.queue`. Desk status changes use `case.status.changed` on `citizen.updates.queue`. Retry queues and dead-letter queues are declared per routing key. SignalR hubs exist at `/hubs/reports` and `/hubs/staff-cases`.

An earlier session saved a real complaint and saw the outbox row published, but the municipal Cases table did not contain that case while the desk was listening. That delivery path is not marked verified.

## Content and announcements — PARTIALLY IMPLEMENTED

Services and announcements are edited on the desk and copied to the citizen database by `PublicContentPublished` on `citizen.content.queue`. English display, unpublish, and republish of holiday “tes” were verified against both databases and the live English page.

Root cause of the empty citizen page: the site language was French, and the notice was published in English only. The sync had already succeeded. The newer empty-state sentence that names the other language is in source and was not on the process that was serving the site.

## AI classification — PARTIALLY IMPLEMENTED

`ComplaintClassificationService` calls an OpenAI-compatible chat endpoint when `AiClassification:ApiKey` is set in User Secrets. Otherwise it uses keywords and says so. The complaint form still has a separate “Ask the assistant” button for category suggestions. A live English test previously returned a keyword suggestion because no key was configured. An Arabic or French description returned “Other” on the process that did not yet contain those keywords.

## Conversational assistant — FAILURE PATH TESTED, LIVE PROVIDER NOT RUN

The assistant calls the configured chat endpoint from the server. Tool functions read only the signed-in citizen’s records or, for staff, aggregates. Citizen names on today’s appointments are included only for Admin and Manager. If the key is missing or the provider fails, the reply is stored with role `fallback` and the page says “Local summary, not AI”.

On 29 November 2026, `Ai_provider_failure_is_not_reported_as_a_successful_answer` passed: a stub that returns HTTP 503 produces `UsedExternalAi = false` and a failure reason. `AiClassification:ApiKey` is not set in either application’s User Secrets, so a genuine provider success was not run.

## Localization — PARTIALLY IMPLEMENTED

SharedContracts contains `SharedResource.ar.resx` and `SharedResource.fr.resx`. Both applications use those resources for data-annotation messages, identity password errors, navigation, status badges, assistant labels, and the appointment and payment screens. Arabic sets `dir="rtl"`, Bootstrap RTL, and Noto Naskh Arabic on both layouts. Number formatting stays on the `en` culture so map coordinates still bind.

Navigation, the appointment calendar, and the payment center are marked `data-i18n="server"`, so the browser phrase list does not translate those regions again. `baladi-language.js` remains for page bodies whose sentences are not yet resource keys. RTL was not opened in a browser in this session: the processes on ports 5128 and 5292 could not be stopped, and they are still the previous build.

## Appointments — DATABASE BEHAVIOR TESTED, CALENDAR UI NOT BROWSER-VERIFIED

Day, week, and month views read office hours, closures, and `Requested` or `Confirmed` counts from each application’s own database. `AppointmentCalendar.Describe` labels a slot Available, Booked, Fully booked, Closed, Blocked, or Past. `AppointmentSlots.Build` is still the booking validator and still omits past and closed times.

Confirmation stays in the desk serializable transaction. The slot count now takes `UPDLOCK, HOLDLOCK`, and a SQL deadlock (error 1205) is retried up to three times. A reschedule onto a full or closed slot keeps the original time and status and sends that decision back. A reschedule onto a free slot moves the appointment and frees the old time.

Passed on 29 November 2026 against BaladiMunicipalityDB: `Calendar_marks_available_booked_full_closed_blocked_and_past`, `Concurrent_bookings_allow_only_one_confirmation_for_capacity_one`, and `Reschedule_keeps_the_original_slot_when_the_new_one_is_full`. SignalR `appointmentChanged` is wired in both hubs and reloads a page that contains `#appointment-calendar`. That reload was not observed in a browser.

## Payments — SANDBOX AND QUEUE TESTED, NO LIVE PROVIDER

Municipal fees use the staff-configured fee and the sandbox simulator. The page says it is a simulation. Tax, electricity, and water use `CatalogSandboxProvider`. A bill is returned only when `SandboxBills` contains that reference and category, and the result is labelled sandbox. Any other reference returns mode `unavailable`, no amount, and no invented balance. There is no official Darayeb, electricity, or water API in this solution, and mode `live` is not used.

Verified outcomes are written to the citizen outbox twice: the existing `CivicOperation` kind `payment` on `citizen.operation.submitted`, and `PaymentEvent` contract version 1 on `citizen.payment.event`. The desk consumes the second on `municipality.payments.queue`. Both paths upsert `MunicipalPayments` by payment id and ignore a version that is not newer, so the two paths do not add the same revenue twice.

Passed on 29 November 2026: `Unknown_utility_reference_does_not_invent_a_balance`, `Configured_sandbox_bill_is_labelled_as_simulation`, `Sandbox_checkout_records_success_decline_and_cancel_without_trusting_the_browser`, `Duplicate_payment_events_do_not_duplicate_revenue`, the five `Payment_event_names_match_verified_status` cases, and `Publish_verified_sandbox_outcomes_to_the_payment_queue`. The last test published a paid event twice plus a declined and a cancelled event through RabbitMQ, let the real `PaymentEventConsumer` persist them, asserted one paid row of 18.00 USD, and deleted the probe rows. A follow-up query found zero rows for `rabbit-probe-20261129`.

Not run: stopping the Municipality Desk process, publishing while it was down, and consuming after a restart. `taskkill` of PID 22508 returned “Access is denied”. The consumer that passed ran inside the test host, not inside the process listening on port 5292.

## Dashboards and navigation — COMPUTED FROM DATABASE ROWS, NOT VIEWED ON THE NEW BUILD

Staff revenue is the sum of `MunicipalPayments` rows whose status is Paid, grouped by category and currency. Declined and cancelled payments are counted and are not added to revenue. Appointment utilization for today comes from `AppointmentCalendar.Describe` for the first active office. The citizen dashboard lists that citizen’s outstanding and recent payment rows. No static KPI values were added. These screens were not opened on the new build.

## Security notes

- Cross-app events go through RabbitMQ. No HTTP call from one app to the other was found for these features.
- Payment status is assigned by the server from a fixed sandbox action, not from a browser success flag.
- The assistant tools do not accept another citizen’s id.
- API keys are read from configuration. They are not hardcoded.
- AI requests are limited to about twelve citizen questions a minute in memory. That limit resets when the process restarts.
- Prompt text tells the model to ignore requests for other people’s data. Enforcement is the tool implementation, not the prompt.

## Database changes still required for a clean start

Citizen and desk civic tables are created with `IF OBJECT_ID` SQL at startup, not by an EF migration snapshot. `ServicePayments` and `MunicipalPayments` gain `Category` and `ProviderMode` in separate batches. The 29 November tests called `CivicSchema.EnsureAsync` and then read and wrote those columns.

## Verification log — 29 November 2026

`dotnet test Baladi.Tests\Baladi.Tests.csproj` passed 14, failed 0, skipped 0. Both web projects compiled to `_buildcheck\testrun` because `Baladi.CitizenPortal.exe` (PID 22744) and `Baladi.MunicipalityDesk.exe` (PID 22508) lock the default `bin` folders. The RabbitMQ container `baladi-rabbitmq` was started for the queue test. It was not accepting connections when the session began.

