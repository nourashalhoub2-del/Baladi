using System.Text.Json;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Messaging;
using Baladi.MunicipalityDesk.Models;
using Baladi.SharedContracts;
using Baladi.SharedContracts.Messages;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Baladi.MunicipalityDesk.Services;

public sealed class DeskOperationsService
{
    private static readonly Guid DefaultOfficeId = Guid.Parse("c0ffee00-0000-4000-8000-000000000001");
    private readonly MunicipalityDbContext _db;
    private readonly RabbitMqOptions _rabbit;
    private readonly IStaffRealtimeNotifier _realtime;

    public DeskOperationsService(MunicipalityDbContext db, IOptions<RabbitMqOptions> rabbit, IStaffRealtimeNotifier realtime)
    {
        _db = db;
        _rabbit = rabbit.Value;
        _realtime = realtime;
    }

    public async Task EnsureDefaultsAsync(CancellationToken cancellationToken = default)
    {
        await CivicSchema.EnsureAsync(_db, cancellationToken);
        if (!await _db.Offices.AnyAsync(cancellationToken))
        {
            _db.Offices.Add(new MunicipalOffice
            {
                OfficeId = DefaultOfficeId,
                NameEn = "Municipal service center",
                NameAr = "مركز الخدمات البلدية",
                NameFr = "Centre des services municipaux",
                AddressEn = "",
                AddressAr = "",
                AddressFr = "",
                IsActive = true
            });
            for (var day = 0; day <= 6; day++)
            {
                var closed = day is 0 or 6;
                _db.OfficeHours.Add(new MunicipalOfficeHour
                {
                    HourId = Guid.NewGuid(),
                    OfficeId = DefaultOfficeId,
                    DayOfWeek = day,
                    IsClosed = closed,
                    Opens = "08:30",
                    Closes = "14:30",
                    BreakStarts = closed ? null : "12:00",
                    BreakEnds = closed ? null : "13:00",
                    SlotMinutes = 30,
                    Capacity = 1
                });
            }
        }

        var marker = await _db.Database.ExecuteSqlRawAsync("""
            IF NOT EXISTS (SELECT 1 FROM CivicSeedMarkers WHERE Name = N'visit-services')
            BEGIN
                UPDATE MunicipalServices SET RequiresAppointment = 1
                WHERE ServiceId IN (
                    'b1a00000-0000-4000-8000-000000000001',
                    'b1a00000-0000-4000-8000-000000000002',
                    'b1a00000-0000-4000-8000-000000000003',
                    'b1a00000-0000-4000-8000-000000000004');
                INSERT INTO CivicSeedMarkers (Name) VALUES (N'visit-services');
            END
            """, cancellationToken);
        _ = marker;
        await _db.SaveChangesAsync(cancellationToken);
        await PublishScheduleAsync(cancellationToken);
        await RepublishVisitServicesAsync(cancellationToken);
    }

    public async Task ApplyAsync(CivicOperation operation, CancellationToken cancellationToken)
    {
        switch (operation.Kind)
        {
            case CivicOperationKinds.Payment:
                await ApplyPaymentAsync(operation, cancellationToken);
                break;
            case CivicOperationKinds.AppointmentRequest:
                await ApplyAppointmentAsync(operation, cancellationToken);
                break;
            case CivicOperationKinds.Application:
                await ApplyApplicationAsync(operation, cancellationToken);
                break;
        }
    }

    public async Task SetAppointmentStatusAsync(Guid id, string status, string? reason, CancellationToken cancellationToken)
    {
        if (status is not ("Confirmed" or "Cancelled" or "Completed" or "NoShow"))
        {
            throw new InvalidOperationException("Choose a municipal appointment status.");
        }

        var appointment = await _db.Appointments.FirstOrDefaultAsync(item => item.AppointmentId == id, cancellationToken)
            ?? throw new InvalidOperationException("Appointment was not found.");
        appointment.Status = status;
        appointment.Reason = reason;
        appointment.Version += 1;
        appointment.UpdatedAtUtc = DateTimeOffset.UtcNow;
        QueueDecision(appointment);
        await _db.SaveChangesAsync(cancellationToken);
        await _realtime.NotifyAppointmentChangedAsync(appointment.AppointmentId, appointment.Status, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<DateOnly, IReadOnlyList<CalendarSlot>>> RangeAsync(
        Guid officeId, DateOnly start, DateOnly end, CancellationToken cancellationToken)
    {
        var hours = await _db.OfficeHours.AsNoTracking().Where(item => item.OfficeId == officeId).ToListAsync(cancellationToken);
        var closures = await _db.OfficeClosures.AsNoTracking()
            .Where(item => item.OfficeId == officeId && item.Date >= start && item.Date <= end).ToListAsync(cancellationToken);
        var utcStart = LebanonTime.ToUtc(start, TimeOnly.MinValue);
        var utcEnd = LebanonTime.ToUtc(end, TimeOnly.MinValue).AddDays(1);
        var counts = await _db.Appointments.AsNoTracking()
            .Where(item => item.OfficeId == officeId && item.StartsAtUtc >= utcStart && item.StartsAtUtc < utcEnd
                && (item.Status == "Requested" || item.Status == "Confirmed"))
            .GroupBy(item => item.StartsAtUtc)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        var result = new Dictionary<DateOnly, IReadOnlyList<CalendarSlot>>();
        for (var day = start; day <= end; day = day.AddDays(1))
        {
            var rule = hours.FirstOrDefault(item => item.DayOfWeek == (int)day.DayOfWeek);
            var closure = closures.FirstOrDefault(item => item.Date == day);
            if (rule is null && closure is null)
            {
                result[day] = [];
                continue;
            }

            var payload = rule is null
                ? new OfficeHourPayload { OfficeId = officeId, DayOfWeek = (int)day.DayOfWeek, IsClosed = true }
                : new OfficeHourPayload
                {
                    OfficeId = rule.OfficeId,
                    DayOfWeek = rule.DayOfWeek,
                    IsClosed = rule.IsClosed,
                    Opens = rule.Opens,
                    Closes = rule.Closes,
                    BreakStarts = rule.BreakStarts,
                    BreakEnds = rule.BreakEnds,
                    SlotMinutes = rule.SlotMinutes,
                    Capacity = rule.Capacity
                };
            var dayStart = LebanonTime.ToUtc(day, TimeOnly.MinValue);
            var taken = counts.Where(item => item.Key >= dayStart && item.Key < dayStart.AddDays(1))
                .ToDictionary(item => item.Key, item => item.Count);
            result[day] = AppointmentCalendar.Describe(day, payload, closure?.Reason, taken);
        }

        return result;
    }

    public async Task SetApplicationStatusAsync(Guid id, string status, CancellationToken cancellationToken)
    {
        if (status is not ("Submitted" or "UnderReview" or "Completed" or "Rejected"))
        {
            throw new InvalidOperationException("Choose an application status.");
        }

        var application = await _db.Applications.FirstOrDefaultAsync(item => item.ApplicationId == id, cancellationToken)
            ?? throw new InvalidOperationException("Application was not found.");
        application.Status = status;
        application.Version += 1;
        application.UpdatedAtUtc = DateTimeOffset.UtcNow;
        Queue(CivicOperationKinds.ApplicationUpdate, application.ApplicationId, application.Version, new ServiceApplicationPayload
        {
            ApplicationId = application.ApplicationId,
            Reference = application.Reference,
            CitizenUserId = application.CitizenUserId,
            ServiceId = application.ServiceId,
            ServiceName = application.ServiceName,
            Details = application.Details,
            Status = application.Status,
            Version = application.Version,
            UpdatedAtUtc = application.UpdatedAtUtc
        }, _rabbit.MunicipalityOperationRoutingKey);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task PublishScheduleAsync(CancellationToken cancellationToken)
    {
        var payload = new OfficeSchedulePayload
        {
            Version = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Offices = await _db.Offices.AsNoTracking().Select(item => new OfficePayload
            {
                OfficeId = item.OfficeId,
                NameEn = item.NameEn,
                NameAr = item.NameAr,
                NameFr = item.NameFr,
                AddressEn = item.AddressEn,
                AddressAr = item.AddressAr,
                AddressFr = item.AddressFr,
                IsActive = item.IsActive
            }).ToListAsync(cancellationToken),
            Hours = await _db.OfficeHours.AsNoTracking().Select(item => new OfficeHourPayload
            {
                OfficeId = item.OfficeId,
                DayOfWeek = item.DayOfWeek,
                IsClosed = item.IsClosed,
                Opens = item.Opens,
                Closes = item.Closes,
                BreakStarts = item.BreakStarts,
                BreakEnds = item.BreakEnds,
                SlotMinutes = item.SlotMinutes,
                Capacity = item.Capacity
            }).ToListAsync(cancellationToken),
            Closures = await _db.OfficeClosures.AsNoTracking().Select(item => new OfficeClosurePayload
            {
                OfficeId = item.OfficeId,
                Date = item.Date,
                Reason = item.Reason
            }).ToListAsync(cancellationToken)
        };
        var contentId = DefaultOfficeId;
        var message = new PublicContentPublished
        {
            MessageId = Guid.NewGuid(),
            ReportId = contentId,
            ContentId = contentId,
            ContentKind = CivicOperationKinds.Schedule,
            Version = payload.Version,
            Payload = JsonSerializer.Serialize(payload),
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };
        _db.OutboxMessages.Add(new OutboxMessage
        {
            MessageId = message.MessageId,
            MessageType = nameof(PublicContentPublished),
            RoutingKey = _rabbit.PublicContentRoutingKey,
            Payload = JsonSerializer.Serialize(message),
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(cancellationToken);
    }

    public Task ApplyPaymentEventAsync(PaymentEvent message, CancellationToken cancellationToken)
    {
        if (message.ContractVersion != PaymentEvent.CurrentContractVersion)
        {
            throw new InvalidOperationException("Unsupported payment contract version.");
        }

        return UpsertPaymentAsync(new PaymentRecordPayload
        {
            PaymentId = message.ReportId,
            InvoiceNumber = message.InvoiceNumber,
            CitizenUserId = message.CitizenUserId,
            ServiceId = message.ServiceId,
            ServiceName = message.ServiceName,
            Description = message.Description,
            Amount = message.Amount,
            Currency = message.Currency,
            Status = message.Status,
            Category = message.Category,
            ProviderMode = message.ProviderMode,
            ProviderReference = message.ProviderReference,
            Version = message.Version,
            UpdatedAtUtc = message.OccurredAtUtc
        }, cancellationToken);
    }

    private async Task ApplyPaymentAsync(CivicOperation operation, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PaymentRecordPayload>(operation.Payload)
            ?? throw new InvalidOperationException("Payment payload was empty.");
        payload.Version = operation.Version;
        await UpsertPaymentAsync(payload, cancellationToken);
    }

    private async Task UpsertPaymentAsync(PaymentRecordPayload payload, CancellationToken cancellationToken)
    {
        var existing = await _db.Payments.FirstOrDefaultAsync(item => item.PaymentId == payload.PaymentId, cancellationToken);
        if (existing is not null && existing.Version >= payload.Version)
        {
            return;
        }

        existing ??= new MunicipalPayment { PaymentId = payload.PaymentId };
        if (_db.Entry(existing).State == EntityState.Detached)
        {
            _db.Payments.Add(existing);
        }

        existing.InvoiceNumber = payload.InvoiceNumber;
        existing.CitizenUserId = payload.CitizenUserId;
        existing.ServiceName = payload.ServiceName;
        existing.Description = payload.Description;
        existing.Amount = payload.Amount;
        existing.Currency = payload.Currency;
        existing.Status = payload.Status;
        existing.Category = string.IsNullOrWhiteSpace(payload.Category) ? PaymentCategories.MunicipalFee : payload.Category;
        existing.ProviderMode = string.IsNullOrWhiteSpace(payload.ProviderMode) ? PaymentProviderModes.Sandbox : payload.ProviderMode;
        existing.ProviderReference = payload.ProviderReference;
        existing.Version = payload.Version;
        existing.UpdatedAtUtc = payload.UpdatedAtUtc;
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task ApplyApplicationAsync(CivicOperation operation, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ServiceApplicationPayload>(operation.Payload)
            ?? throw new InvalidOperationException("Application payload was empty.");
        var existing = await _db.Applications.FirstOrDefaultAsync(item => item.ApplicationId == payload.ApplicationId, cancellationToken);
        if (existing is not null && existing.Version >= operation.Version)
        {
            return;
        }

        existing ??= new MunicipalApplication { ApplicationId = payload.ApplicationId };
        if (_db.Entry(existing).State == EntityState.Detached)
        {
            _db.Applications.Add(existing);
        }

        existing.Reference = payload.Reference;
        existing.CitizenUserId = payload.CitizenUserId;
        existing.ServiceId = payload.ServiceId;
        existing.ServiceName = payload.ServiceName;
        existing.Details = payload.Details;
        existing.Status = payload.Status;
        existing.Version = operation.Version;
        existing.UpdatedAtUtc = payload.UpdatedAtUtc;
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task ApplyAppointmentAsync(CivicOperation operation, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<AppointmentRequestPayload>(operation.Payload)
            ?? throw new InvalidOperationException("Appointment payload was empty.");
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await ApplyAppointmentCoreAsync(payload, cancellationToken);
                return;
            }
            catch (Exception ex) when (attempt < 3 && IsDeadlock(ex))
            {
                _db.ChangeTracker.Clear();
            }
        }
    }

    private static bool IsDeadlock(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqlException sql && sql.Number == 1205)
            {
                return true;
            }
        }

        return false;
    }

    private async Task ApplyAppointmentCoreAsync(AppointmentRequestPayload payload, CancellationToken cancellationToken)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        var existing = await _db.Appointments.FirstOrDefaultAsync(item => item.AppointmentId == payload.AppointmentId, cancellationToken);
        if (existing is not null && existing.Version >= payload.Version)
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        if (payload.Action == "cancel" && existing is not null)
        {
            existing.Status = "Cancelled";
            existing.Version = payload.Version;
            existing.UpdatedAtUtc = DateTimeOffset.UtcNow;
            QueueDecision(existing);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            await _realtime.NotifyAppointmentChangedAsync(existing.AppointmentId, existing.Status, cancellationToken);
            return;
        }

        var localDate = DateOnly.FromDateTime(LebanonTime.ToLocal(payload.StartsAtUtc));
        var hours = await _db.OfficeHours.AsNoTracking().FirstOrDefaultAsync(
            item => item.OfficeId == payload.OfficeId && item.DayOfWeek == (int)localDate.DayOfWeek, cancellationToken);
        var closed = await _db.OfficeClosures.AsNoTracking().Where(item => item.OfficeId == payload.OfficeId).Select(item => item.Date).ToListAsync(cancellationToken);
        var open = hours is null ? [] : AppointmentSlots.Build(localDate, new OfficeHourPayload
        {
            OfficeId = hours.OfficeId,
            DayOfWeek = hours.DayOfWeek,
            IsClosed = hours.IsClosed,
            Opens = hours.Opens,
            Closes = hours.Closes,
            BreakStarts = hours.BreakStarts,
            BreakEnds = hours.BreakEnds,
            SlotMinutes = hours.SlotMinutes,
            Capacity = hours.Capacity
        }, closed);
        var allowed = open.Any(item => item.Start == payload.StartsAtUtc);
        var occupied = await _db.Database.SqlQueryRaw<Guid>(
            """
            SELECT AppointmentId AS Value
            FROM MunicipalAppointments WITH (UPDLOCK, HOLDLOCK)
            WHERE OfficeId = {0} AND StartsAtUtc = {1} AND AppointmentId <> {2}
              AND Status IN (N'Confirmed', N'Requested')
            """,
            payload.OfficeId, payload.StartsAtUtc, payload.AppointmentId).ToListAsync(cancellationToken);
        var taken = occupied.Count;
        var full = !allowed || hours is null || taken >= hours.Capacity;
        if (payload.Action == "reschedule" && existing is not null && full)
        {
            existing.Reason = "The selected time is outside office hours or already fully booked.";
            existing.Version = payload.Version;
            existing.UpdatedAtUtc = DateTimeOffset.UtcNow;
            QueueDecision(existing);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            await _realtime.NotifyAppointmentChangedAsync(existing.AppointmentId, existing.Status, cancellationToken);
            return;
        }

        existing ??= new MunicipalAppointment { AppointmentId = payload.AppointmentId, Reference = payload.Reference };
        if (_db.Entry(existing).State == EntityState.Detached)
        {
            _db.Appointments.Add(existing);
        }

        existing.Reference = payload.Reference;
        existing.CitizenUserId = payload.CitizenUserId;
        existing.CitizenName = payload.CitizenName;
        existing.ServiceId = payload.ServiceId;
        existing.ServiceName = payload.ServiceName;
        existing.OfficeId = payload.OfficeId;
        existing.Notes = payload.Notes;
        existing.StartsAtUtc = payload.StartsAtUtc;
        existing.EndsAtUtc = payload.EndsAtUtc;
        existing.Status = full ? "Rejected" : "Confirmed";
        existing.Reason = full ? "The selected time is outside office hours or already fully booked." : null;
        existing.Version = payload.Version;
        existing.UpdatedAtUtc = DateTimeOffset.UtcNow;
        QueueDecision(existing);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await _realtime.NotifyAppointmentChangedAsync(existing.AppointmentId, existing.Status, cancellationToken);
    }

    private async Task RepublishVisitServicesAsync(CancellationToken cancellationToken)
    {
        var services = await _db.MunicipalServices.Where(item => item.RequiresAppointment && item.Version == 1).ToListAsync(cancellationToken);
        foreach (var service in services)
        {
            service.Version = 2;
            service.UpdatedAtUtc = DateTimeOffset.UtcNow;
            _db.OutboxMessages.Add(PublicContentPublisher.ServiceMessage(service, _rabbit.PublicContentRoutingKey));
        }

        if (services.Count > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
    }

    private void QueueDecision(MunicipalAppointment appointment)
    {
        Queue(CivicOperationKinds.AppointmentDecision, appointment.AppointmentId, appointment.Version, new AppointmentDecisionPayload
        {
            AppointmentId = appointment.AppointmentId,
            Reference = appointment.Reference,
            Status = appointment.Status,
            Reason = appointment.Reason,
            StartsAtUtc = appointment.StartsAtUtc,
            EndsAtUtc = appointment.EndsAtUtc,
            Version = appointment.Version
        }, _rabbit.MunicipalityOperationRoutingKey);
    }

    private void Queue(string kind, Guid subjectId, long version, object payload, string routingKey)
    {
        var operation = new CivicOperation
        {
            MessageId = Guid.NewGuid(),
            ReportId = subjectId,
            Kind = kind,
            Version = version,
            Payload = JsonSerializer.Serialize(payload),
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };
        _db.OutboxMessages.Add(new OutboxMessage
        {
            MessageId = operation.MessageId,
            MessageType = nameof(CivicOperation),
            RoutingKey = routingKey,
            Payload = JsonSerializer.Serialize(operation),
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
    }
}