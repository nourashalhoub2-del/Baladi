# Baladi feature completion report

## Announcement root cause

The holiday “tes” was not missing from the database.

- Municipality Desk stored it as published, English only (`PublishEnglish = 1`, Arabic and French off).
- The outbox row `PublicContentPublished` / `municipality.content.published` was confirmed by RabbitMQ (`PublishedAtUtc` set, `LastError` empty).
- Citizen database `PublicAnnouncements` contained the same id, title, and published flag.
- `http://localhost:5128/PublicInfo/Announcements` with an English UI culture returned the holiday.
- The same URL with the site language set to French returned “Aucune annonce n'est publiée dans cette langue.” The browser language control was on Français.

English-only publication is shown only in English. That matches the language rule. The page did not say that a notice existed in another language, so a French session looked like a failed publish.

Unpublish and republish were then run through the live outbox:

- Version 2, `IsPublished = 0`, was published and the English page hid the holiday.
- Version 3, `IsPublished = 1`, was published and the citizen row returned to published. The holiday is published again.

The citizen page now says which other languages have notices when the current language has none. That text is in the new build. The processes already listening on ports 5128 and 5292 could not be replaced (`Access is denied`), so that sentence is not on the process that is currently serving the site.

## Payment root cause

The previous sandbox only did one thing: from a complaint, the citizen typed the word SANDBOX and the server stored a fixed 5.00 USD payment. There was no invoice, no configured municipal fee, no decline, no cancellation, and Municipality Desk had no payment record. Card numbers were already not stored. The success flag was not taken from the browser; the gap was that the workflow was not a municipal invoice flow.

The same sandbox service now:

- Issues an invoice only when staff have saved a fee and currency on the service. No fee is invented.
- Lets the citizen choose simulate success, decline, or cancel. The server maps that action to the status. A paid invoice is not paid again.
- Writes a unique sandbox reference and sends the result through the outbox to Municipality Desk.

This path was compiled. It was not exercised in the browser because the listening processes could not be restarted.

## What was added

- Service fee and “requires appointment” flags, edited by administrators and managers, synchronized with the service catalog.
- Citizen invoices, checkout, receipt, and history. Desk payment list, status filters, and a sandbox total of paid rows.
- Citizen and staff assistants that answer from published services, announcements, offices, and the signed-in user’s own complaints, invoices, and appointments. Document lists are not invented. Staff who are not administrators or managers do not receive citizen names in assistant answers.
- Office hours, closed days, appointment requests, desk confirmation with a serializable capacity check, cancel, and reschedule.
- Service applications submitted by citizens and updated by administrators or managers.
- Dashboard counts and the navigation entries for both applications.
- A separate RabbitMQ queue for these operations so they are not mixed into the complaint queues.

## Database changes

Created or extended only when the new process starts:

- `PublicServices` / `MunicipalServices`: `RequiresAppointment`, `FeeAmount`, `FeeCurrency`.
- `ServicePayments`: nullable `ReportId`, plus `ServiceId`, `InvoiceNumber`, `Description`, `ServiceName`, `Version`.
- Citizen: `CitizenAppointments`, `ServiceApplications`, `PublicOffices`, `PublicOfficeHours`, `PublicOfficeClosures`, `ScheduleMarkers`, `AssistantTurns`.
- Desk: `MunicipalOffices`, `MunicipalOfficeHours`, `MunicipalOfficeClosures`, `MunicipalAppointments`, `MunicipalPayments`, `MunicipalApplications`, `AssistantTurns`, `CivicSeedMarkers`.

The desk process that started during this session did create the desk tables, one municipal service center with Monday–Friday 08:30–14:30 (break 12:00–13:00, 30-minute slots, capacity 1), and marked building permits, occupancy certificates, municipal clearance, and business permits as visit services. No street address and no fee were invented. The citizen tables were not created because that startup batch referenced a new column before SQL Server had committed it. The batch is now split into separate statements.

## Tests actually executed

| Test | Result |
| --- | --- |
| English page shows published holiday “tes” | Passed on the running Citizen Portal |
| French page hides that English-only holiday | Passed. This was the reported empty state |
| Unpublish through the outbox | Passed. Citizen row version 2, `IsPublished = 0`, English page hid it |
| Republish through the outbox | Passed. Citizen row version 3, `IsPublished = 1` |
| `dotnet build` of both web projects | Passed, 0 errors |
| New citizen startup against SQL Server | Failed once: `Invalid column name 'InvoiceNumber'` because several SQL statements were in one batch. The statements are now separate. A later build succeeded. |
| Invoice, decline, cancel, assistant, and appointment clicks on ports 5128 and 5292 | Not run. Those processes could not be stopped |

## How to demonstrate after restart

Stop the Citizen Portal and Municipality Desk processes that are already listening, then start each project again.

1. On the citizen site, set the language to English and open Announcements. The holiday “tes” is there. Switch to French and the page should say the notice is available in English.
2. Sign in to Municipality Desk as an administrator. Open a service and enter a fee and currency only if you want an invoice. Leave the fee empty to keep the service free of a charge.
3. As a citizen, open My Payments, request an invoice, and use the three sandbox buttons. The receipt says the payment is simulated. The same invoice appears under Payments and finance on the desk.
4. Open Office hours to change a day or add a closed day. As a citizen, book a visit service. A second booking of the same slot is rejected by the desk. Cancel from either side.
5. Ask the assistant “What municipal services are available?” and “What documents are required?”. The second answer must say the document list has not been published.

## Remaining limitations

- The processes on ports 5128 and 5292 were not replaced in this session.
- No real payment provider is configured. Every payment is sandbox.
- Fees, required documents, and office street addresses stay empty until staff enter them.
- Assistant answers are grounded in database facts. An external model is not required and was not called.
- Appointment confirmation still depends on RabbitMQ. Until the desk consumer runs, a booking stays Requested.
