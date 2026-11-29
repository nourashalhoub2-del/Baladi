# Baladi team progress update

Date: 29 November 2026. Branch: `dev`.

This file is the current status for teammates. `BALADI_FUNCTIONAL_AUDIT.md` and `BALADI_FINAL_COMPLETION_REPORT.md` are earlier checks from the same day. They stop at 14 tests and do not include the Gemini model change, assistant Markdown work, or the assistant routing fix.

A feature is **verified** only when the named automated test passed in the run recorded below, or when an earlier check named in that section actually observed it. Everything else is implemented in source and still needs a test.

No API keys, passwords, or connection strings with credentials are included here. Those values stay in User Secrets or environment variables.

## 1. Project overview and architecture

Baladi is a Lebanese municipal platform made of two ASP.NET Core MVC applications on .NET 8:

| Application | Local URL | Database |
| --- | --- | --- |
| Baladi.CitizenPortal | `http://localhost:5128` | `BaladiCitizenDB` |
| Baladi.MunicipalityDesk | `http://localhost:5292` | `BaladiMunicipalityDB` |

Shared message and helper types live in `Baladi.SharedContracts`. Each web project references only that library. The apps do not call each other over HTTP and do not read each other's database.

Cross-app events go through RabbitMQ. Exchange `baladi.events` is a topic exchange. Each app writes an outbox row in the same database transaction as its own change, then publishes. Consumers are idempotent and version-aware. Retry queues and dead-letter queues are declared per routing key.

Identity stores are separate. Citizens register themselves. Staff roles are Admin, Manager, and Staff. A fallback authorization policy requires an authenticated user on both apps. UI culture can be Arabic or French. Model binding stays on `en` so numbers and coordinates still bind. The culture cookie is `.AspNetCore.Culture=c=en|uic=ar` or `uic=fr`.

Default SQL connection strings use Windows authentication and `TrustServerCertificate=True`. They do not contain passwords.

## 2. Citizen Portal functionality

Implemented in source:

- Citizen registration, login, and profile. Password rules require 8 characters with upper, lower, and a digit. Password reset and email confirmation are not implemented.
- Complaints: create, list, details, and edit or cancel while the status is still Submitted. The create form can ask for a category suggestion.
- Published services, announcements, offices, and locations copied from the desk.
- Service applications.
- Appointment calendar (day, week, month) and booking requests.
- Payments. Municipal fees use the staff-configured amount and a labelled sandbox checkout. Tax, electricity, and water return a bill only when that reference is listed under `SandboxBills`. Any other reference is unavailable and does not invent a balance.
- A personal dashboard built from that citizen's own rows.
- A conversational assistant that stores the thread and answers from the signed-in citizen's records plus published service facts.
- Arabic, English, and French resources for navigation, validation, identity errors, status badges, and the appointment and payment screens. Those regions set `data-i18n="server"` so the browser phrase list does not translate them again. `baladi-language.js` still covers sentences that are not resource keys. Arabic sets `dir="rtl"`, Bootstrap RTL, and Noto Naskh Arabic.

Verified by automated tests:

- Appointment slot labels: Available, Booked, Fully booked, Closed, Blocked, and Past.
- One confirmation wins when two bookings compete for a capacity of one. Cancelling frees the slot.
- A reschedule onto a full slot keeps the original time. A reschedule onto a free slot moves it.
- Sandbox checkout records Paid, Declined, and Cancelled from the server action, not from a browser success flag.
- An unknown utility reference does not invent a balance. A configured sandbox bill is labelled as a simulation.
- Duplicate payment events do not add revenue twice.

Not verified in a browser on this build: the calendar, payment center, dashboard, RTL layout, and the assistant conversation page. Complaint delivery into the desk `Cases` table was not rechecked in this session.

## 3. Municipality Desk functionality

Implemented in source:

- Staff login. The first Admin is created from `SeedAdmin:Email` and `SeedAdmin:Password` in User Secrets. In Development, an existing admin password is re-aligned to that secret on startup.
- Cases from citizen complaints, status changes, internal notes, and history. Notes stay in the municipal database.
- Municipal services, offices, departments, and announcements. Publishing sends a public-content event to the citizen app.
- Appointment confirmation inside a serializable transaction. The slot count uses `UPDLOCK, HOLDLOCK`. SQL deadlock 1205 is retried up to three times.
- Payment records. `PaymentEvent` and the older civic payment operation upsert the same payment id. A version that is not newer is ignored, so revenue is not doubled.
- Dashboard totals from paid `MunicipalPayments`, grouped by category and currency. Declined and cancelled rows are counted and are not added to revenue. Today's appointment utilization comes from the calendar for the first active office.
- A staff assistant. Citizen names on today's appointments are included only for Admin and Manager.

Verified by the same booking, reschedule, payment, and RabbitMQ tests listed above. The payment consumer test hosted `PaymentEventConsumer` inside the test process. It published one paid event twice, plus a declined event and a cancelled event, and asserted one paid row of 18.00 USD. Probe rows for `rabbit-probe-20261129` were deleted.

Not verified: stopping the desk process, publishing while it is down, and consuming after a website restart. The dashboard and calendar were not opened in a browser on this build.

An earlier check did confirm English announcement publish, unpublish, and republish against both databases. An empty citizen page in that check was caused by a French UI culture while the notice was English only.

## 4. RabbitMQ integration and SharedContracts

| Direction | Routing key | Queue |
| --- | --- | --- |
| Citizen to desk | `report.created`, `report.details.changed`, `report.cancelled` | `municipality.cases.queue` |
| Desk to citizen | `case.status.changed` | `citizen.updates.queue` |
| Desk to citizen | `municipality.content.published` | `citizen.content.queue` |
| Citizen to desk | `citizen.operation.submitted` | `municipality.operations.queue` |
| Desk to citizen | `municipality.operation.updated` | `citizen.operations.queue` |
| Citizen to desk | `citizen.payment.event` | `municipality.payments.queue` |

`PaymentEvent` contract version is 1. Civic tables are created by `CivicSchema` at startup with `IF OBJECT_ID` SQL, not by an EF snapshot. `Category` and `ProviderMode` are added in their own batches.

SharedContracts also holds:

- Chat client `MunicipalAiChat` and provider error classification.
- `AssistantMarkdown` for safe assistant HTML.
- Appointment calendar description and booking-slot validation.
- Service catalog, Lebanon geography and time helpers, and Arabic/French resources.
- Report, case, content, civic-operation, and payment message contracts.

SignalR hubs are `/hubs/reports` and `/hubs/staff-cases`. `appointmentChanged` is wired to reload a page that contains `#appointment-calendar`. That reload was not watched in a browser.

There is no official tax, electricity, or water provider. Mode `live` is unused. Sandbox checkout is a simulation and the page says so.

## 5. Gemini AI integration

Both apps call Gemini through its OpenAI-compatible chat endpoint. The key is not in source.

| Setting | Value |
| --- | --- |
| Endpoint | `https://generativelanguage.googleapis.com/v1beta/openai/chat/completions` |
| Model | `gemini-3.5-flash-lite` |
| Authentication | `Authorization: Bearer` with `AiClassification:ApiKey` from User Secrets |
| Temperature | 0.2 |
| Client name | `baladi-ai` |

`gemini-2.5-flash` is deprecated. A live call with the configured key returned HTTP 404 and told new users that model is no longer available. `gemini-3.5-flash-lite` is Google's documented replacement, it was present on this key's model list, and a live chat completion plus a tool call returned HTTP 200. Input and output for that model are on the free tier. Google Search grounding is not. Free-tier prompts may be used by Google to improve its products. Do not send secrets in a question.

The client classifies failures and does not present them as a model answer:

| Result | Failure kind |
| --- | --- |
| 401 or 403 | authentication |
| 404, or 400 whose message mentions the model | invalid-model |
| 429 | quota |
| 408 or 500 and above | unavailable, retried up to 3 times |
| No HTTP response | network |
| Timeout | timeout |

Logged text includes the HTTP status and a short provider message. API keys and Bearer tokens are redacted. The key and the Authorization header are not logged. If the provider fails, or no key is configured, the stored role is `fallback` and the page says it is a local summary, not an AI answer.

Verified in this run: HTTP 503, invalid model, authentication failure, key redaction, and `Gemini_chat_completion_returns_text` against the live endpoint. The website processes that were already listening were not restarted, so this does not prove the pages on ports 5128 and 5292 are serving the new model.

## 6. AI assistant improvements

Citizen and staff assistants still use the same Gemini client, the same conversation table, and the same fallback rule.

Citizen answers are constrained by tool data:

- `RequiresAppointment` is the real setting. If it is false, the booking path is omitted and the prompt says not to recommend booking. If it is true, the path is `/Appointments/Book?serviceId={id}` and the model is told not to invent days or times.
- A fee is reported only when staff published both an amount and a currency. Otherwise the answer says the municipality has not published a fee yet.
- There is no required-documents column. The tool always says documents have not been published yet.
- The application path is `/Applications`.
- An empty service search returns at most 6 brief matches. A named search returns at most 4. Complaints, appointments, and invoices sent to the model are capped at 4 and limited to the signed-in user.
- The prompt asks for a short structured answer and at most one follow-up when the service or record is ambiguous.

`AssistantMarkdown.ToHtml` renders paragraphs, lists, and bold text. A link is kept only when it is a relative Baladi route, or `https` on `localhost` or `127.0.0.1`, with a small allowlist of query keys. `javascript:` URLs, other hosts, and raw HTML are not turned into links or tags. User messages stay encoded plain text. Assistant and fallback messages use the renderer. The thread is marked `data-i18n="server"` so the phrase bridge does not rewrite the answer.

Verified: service facts for required and non-required appointments, safe internal links and bold text, and rejection of untrusted and script URLs. Not verified in the browser: how a live Gemini paragraph looks on the assistant page.

## 7. GET/POST routing and security fixes

`/Assistant/Ask` used to accept only POST. Opening that address, or refreshing it, produced HTTP 405 before the action ran. The same gap existed on the desk.

Both controllers now have a GET `Ask` that redirects to the conversation. POST `Ask` and POST `Clear` still require the anti-forgery token. A successful POST saves the user turn and the assistant or fallback turn, then redirects to the conversation so the answer is shown with the existing history. An empty question redirects and saves nothing.

Both assistant forms use `asp-controller="Assistant"`, `asp-action="Ask"`, `method="post"`, the anti-forgery token, and `type="submit"`. No script posts to `/Assistant/Ask`. The complaint suggestion script still posts to `/api/complaint-assistant/suggest`.

Other security rules that remain in place:

- API keys and the RabbitMQ password are configuration values, not source literals.
- Assistant tools do not take another person's user id.
- Citizen questions are limited to about 12 per minute in memory. The limit resets when the process restarts.
- Payment status is assigned by the server.

Verified by `Opening_the_ask_address_returns_the_conversation_instead_of_method_not_allowed`, `Posting_a_question_keeps_the_answer_in_the_conversation`, `Staff_post_keeps_the_answer_in_the_conversation`, and `Assistant_forms_post_to_ask_with_a_submit_button`.

## 8. Latest verified build and test results

Command, run on 29 November 2026 after the assistant routing fix:

```powershell
dotnet test Baladi.Tests\Baladi.Tests.csproj -p:BaladiBuildOut="C:\Users\Lenovo\Projects\Baladi\_buildcheck\testrun\\" --nologo --verbosity minimal
```

Result: **Passed 27, Failed 0, Skipped 0.** Exit code 0. Duration of the test run itself was about 8 seconds. The full command, including restore and compile, took about 86 seconds.

Both web projects compiled with 0 errors into `_buildcheck\testrun`. That alternate output folder exists because the default `bin` folders can be locked by processes that are already running. `_buildcheck` is local build output and is listed in `.gitignore`.

The 27 tests are:

1. `Calendar_marks_available_booked_full_closed_blocked_and_past`
2. `Unknown_utility_reference_does_not_invent_a_balance`
3. `Configured_sandbox_bill_is_labelled_as_simulation`
4. `Ai_provider_failure_is_not_reported_as_a_successful_answer`
5. `Invalid_model_is_not_reported_as_a_successful_answer`
6. `Authentication_failure_is_not_reported_as_a_successful_answer`
7. `Provider_error_text_does_not_keep_a_key`
8. `Payment_event_names_match_verified_status` for Issued, Paid, Declined, Cancelled, and Pending (five cases)
9. `Concurrent_bookings_allow_only_one_confirmation_for_capacity_one`
10. `Reschedule_keeps_the_original_slot_when_the_new_one_is_full`
11. `Duplicate_payment_events_do_not_duplicate_revenue`
12. `Sandbox_checkout_records_success_decline_and_cancel_without_trusting_the_browser`
13. `Publish_verified_sandbox_outcomes_to_the_payment_queue`
14. `Gemini_chat_completion_returns_text`
15. Five assistant reply tests for appointment facts and Markdown links
16. Four assistant submission tests for GET redirect, citizen POST, staff POST, and form markup

`Gemini_chat_completion_returns_text` and the RabbitMQ payment test read User Secrets from the machine that runs them. They fail closed, with an explicit message, when those secrets or the broker are missing. They do not embed the key or the broker password.

## 9. Work completed in this development session

Everything below was still local on `dev` after commit `1ef3cd2` and is included in this update.

- Civic citizen and desk flows: services, announcements, applications, documents, locations, appointments, and payments.
- Sandbox payment adapters, versioned `PaymentEvent`, outbox publishing, and idempotent desk consumption.
- Appointment calendar description, serializable confirmation, deadlock retry, and reschedule rules.
- Dashboards computed from stored rows.
- Arabic, English, and French resources, with RTL markup for Arabic.
- Gemini chat client, model `gemini-3.5-flash-lite`, classified provider errors, and labelled fallback.
- Assistant prompts and service facts that follow the real appointment setting and published fees.
- Safe Markdown rendering for assistant replies.
- GET `/Assistant/Ask` redirect on both apps, with POST, anti-forgery, and conversation history preserved.
- `Baladi.Tests` covering the items in section 8.
- `docker-compose.yml` for a new RabbitMQ container. An existing `baladi-rabbitmq` container should be started, not recreated.

The Gemini API key, endpoint, and model were not changed again while fixing the HTTP 405 error.

## 10. Remaining tasks and integration testing

Still needs a person or a browser:

- Restart Citizen Portal and Municipality Desk so they load this build. Processes that were already listening on 5128 and 5292 during this session kept serving the previous binaries. This session did not stop them.
- Open the assistant, send a question, and confirm the answer renders links and bold text without a 405 page.
- Open the appointment calendar, payment center, both dashboards, and Arabic RTL on the new build.
- Submit a citizen complaint and confirm a row appears in municipal Cases while the desk is running. An earlier session saw the outbox publish without a matching case. That path is not verified.
- Stop the desk, publish a payment event, restart the desk, and confirm the consumer writes the row. The automated test hosted the consumer itself. That is not a restart of the website.
- Connect an official tax, electricity, or water provider if one is supplied later. Do not invent balances until then.
- Password reset and email confirmation, if the course still requires them.
- A required-documents field, if staff need to publish one. Until that column exists, the assistant must keep saying documents are not published.

## 11. Setup instructions for teammates

From a fresh clone of `dev`:

```powershell
git clone https://github.com/nourashalhoub2-del/Baladi.git
cd Baladi
git checkout dev
dotnet restore Baladi.sln
dotnet build Baladi.sln
```

SQL Server must be running locally. The default databases are `BaladiCitizenDB` and `BaladiMunicipalityDB`, with Windows authentication. Civic tables are created when each app starts. Identity migrations still have to be applied before accounts work. See `README.md` and apply them only when the team agrees. Do not drop an existing database.

RabbitMQ: if a container named `baladi-rabbitmq` already exists, run `docker start baladi-rabbitmq`. Do not recreate it or delete its volume. On a new machine, `docker compose up -d` starts one. Set `RABBITMQ_PASSWORD` in the environment before compose, because the compose file falls back to the placeholder `change-me`. Then store the same username and password in User Secrets. Do not commit them.

```powershell
dotnet user-secrets set "RabbitMq:UserName" "baladi" --project Baladi.CitizenPortal
dotnet user-secrets set "RabbitMq:Password" "<RABBITMQ_PASSWORD>" --project Baladi.CitizenPortal
dotnet user-secrets set "RabbitMq:UserName" "baladi" --project Baladi.MunicipalityDesk
dotnet user-secrets set "RabbitMq:Password" "<RABBITMQ_PASSWORD>" --project Baladi.MunicipalityDesk
dotnet user-secrets set "SeedAdmin:Email" "admin@baladi.local" --project Baladi.MunicipalityDesk
dotnet user-secrets set "SeedAdmin:Password" "<STRONG_LOCAL_ADMIN_PASSWORD>" --project Baladi.MunicipalityDesk
dotnet user-secrets set "AiClassification:ApiKey" "<GEMINI_API_KEY>" --project Baladi.CitizenPortal
dotnet user-secrets set "AiClassification:ApiKey" "<GEMINI_API_KEY>" --project Baladi.MunicipalityDesk
dotnet user-secrets set "AiClassification:Model" "gemini-3.5-flash-lite" --project Baladi.CitizenPortal
dotnet user-secrets set "AiClassification:Model" "gemini-3.5-flash-lite" --project Baladi.MunicipalityDesk
```

The staff seed password needs 8 characters, one uppercase letter, one lowercase letter, and one digit. If an old User Secret still sets the model to `gemini-2.5-flash`, replace it. That model returns 404 for new keys. The endpoint default in source is already the Gemini chat-completions URL. Do not put the key in `appsettings.json`.

Run each app in its own terminal:

```powershell
dotnet run --project Baladi.CitizenPortal --launch-profile http
dotnet run --project Baladi.MunicipalityDesk --launch-profile http
```

Tests:

```powershell
dotnet test Baladi.Tests\Baladi.Tests.csproj
```

If a running app locks `bin`, add `-p:BaladiBuildOut="<path>\testrun\\"`. Do not commit that folder.

The live Gemini test and the RabbitMQ payment test need the User Secrets above, plus a broker that is accepting connections. Without them those two tests stop with an explicit message instead of calling a provider or a broker.
