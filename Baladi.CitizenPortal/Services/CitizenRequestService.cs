using System.Text.Json;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Messaging;
using Baladi.CitizenPortal.Models;
using Baladi.SharedContracts;
using Baladi.SharedContracts.Messages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Baladi.CitizenPortal.Services;

public sealed class CitizenRequestService
{
    private readonly CitizenDbContext _db;
    private readonly RabbitMqOptions _rabbit;
    private readonly ICitizenRealtimeNotifier _realtime;

    public CitizenRequestService(CitizenDbContext db, IOptions<RabbitMqOptions> rabbit, ICitizenRealtimeNotifier realtime)
    {
        _db = db;
        _rabbit = rabbit.Value;
        _realtime = realtime;
    }

    public async Task<CitizenAppointment> BookAsync(string userId, string? name, Guid serviceId, Guid officeId,
        DateTimeOffset startsAtUtc, string? notes, CancellationToken cancellationToken)
    {
        var service = await _db.PublicServices.AsNoTracking()
            .FirstOrDefaultAsync(item => item.ServiceId == serviceId && item.IsActive && item.RequiresAppointment, cancellationToken)
            ?? throw new InvalidOperationException("This service is not open for appointments.");
        var office = await _db.Offices.AsNoTracking().FirstOrDefaultAsync(item => item.OfficeId == officeId && item.IsActive, cancellationToken)
            ?? throw new InvalidOperationException("That office is not published.");
        await EnsureSlotIsOpenAsync(officeId, startsAtUtc, null, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var appointment = new CitizenAppointment
        {
            AppointmentId = Guid.NewGuid(),
            Reference = "APT-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(),
            CitizenUserId = userId,
            ServiceId = service.ServiceId,
            ServiceName = service.NameEn,
            OfficeId = office.OfficeId,
            OfficeName = office.NameEn,
            StartsAtUtc = startsAtUtc,
            EndsAtUtc = startsAtUtc.AddMinutes(await SlotMinutesAsync(officeId, startsAtUtc, cancellationToken)),
            Status = "Requested",
            Notes = notes?.Trim(),
            Version = 1,
            UpdatedAtUtc = now
        };
        _db.Appointments.Add(appointment);
        Queue(CivicOperationKinds.AppointmentRequest, appointment.AppointmentId, 1, new AppointmentRequestPayload
        {
            AppointmentId = appointment.AppointmentId,
            Reference = appointment.Reference,
            CitizenUserId = userId,
            CitizenName = name,
            ServiceId = service.ServiceId,
            ServiceName = service.NameEn,
            OfficeId = office.OfficeId,
            StartsAtUtc = appointment.StartsAtUtc,
            EndsAtUtc = appointment.EndsAtUtc,
            Notes = appointment.Notes,
            Action = "book",
            Version = 1
        });
        await _db.SaveChangesAsync(cancellationToken);
        await _realtime.NotifyAppointmentChangedAsync(userId, appointment.AppointmentId, appointment.Status, cancellationToken);
        return appointment;
    }

    public async Task CancelAsync(Guid appointmentId, string userId, CancellationToken cancellationToken)
    {
        var appointment = await OwnedAsync(appointmentId, userId, cancellationToken);
        if (appointment.Status is "Cancelled" or "Completed" or "Rejected" or "NoShow")
        {
            throw new InvalidOperationException("This appointment can no longer be cancelled.");
        }

        appointment.Version += 1;
        appointment.UpdatedAtUtc = DateTimeOffset.UtcNow;
        Queue(CivicOperationKinds.AppointmentRequest, appointment.AppointmentId, appointment.Version, RequestFrom(appointment, "cancel"));
        await _db.SaveChangesAsync(cancellationToken);
        await _realtime.NotifyAppointmentChangedAsync(userId, appointment.AppointmentId, appointment.Status, cancellationToken);
    }

    public async Task RescheduleAsync(Guid appointmentId, string userId, DateTimeOffset startsAtUtc, CancellationToken cancellationToken)
    {
        var appointment = await OwnedAsync(appointmentId, userId, cancellationToken);
        if (appointment.Status is "Cancelled" or "Completed" or "Rejected" or "NoShow")
        {
            throw new InvalidOperationException("This appointment can no longer be rescheduled.");
        }

        await EnsureSlotIsOpenAsync(appointment.OfficeId, startsAtUtc, appointment.AppointmentId, cancellationToken);
        appointment.StartsAtUtc = startsAtUtc;
        appointment.EndsAtUtc = startsAtUtc.AddMinutes(await SlotMinutesAsync(appointment.OfficeId, startsAtUtc, cancellationToken));
        appointment.Status = "Requested";
        appointment.Version += 1;
        appointment.UpdatedAtUtc = DateTimeOffset.UtcNow;
        Queue(CivicOperationKinds.AppointmentRequest, appointment.AppointmentId, appointment.Version, RequestFrom(appointment, "reschedule"));
        await _db.SaveChangesAsync(cancellationToken);
        await _realtime.NotifyAppointmentChangedAsync(userId, appointment.AppointmentId, appointment.Status, cancellationToken);
    }

    public async Task<ServiceApplication> ApplyAsync(string userId, Guid serviceId, string details, CancellationToken cancellationToken)
    {
        var service = await _db.PublicServices.AsNoTracking()
            .FirstOrDefaultAsync(item => item.ServiceId == serviceId && item.IsActive, cancellationToken)
            ?? throw new InvalidOperationException("That municipal service is not published.");
        if (string.IsNullOrWhiteSpace(details))
        {
            throw new InvalidOperationException("Describe what you need from the municipality.");
        }

        var now = DateTimeOffset.UtcNow;
        var application = new ServiceApplication
        {
            ApplicationId = Guid.NewGuid(),
            Reference = "APP-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(),
            CitizenUserId = userId,
            ServiceId = service.ServiceId,
            ServiceName = service.NameEn,
            Details = details.Trim(),
            Status = "Submitted",
            Version = 1,
            UpdatedAtUtc = now
        };
        _db.Applications.Add(application);
        Queue(CivicOperationKinds.Application, application.ApplicationId, 1, new ServiceApplicationPayload
        {
            ApplicationId = application.ApplicationId,
            Reference = application.Reference,
            CitizenUserId = userId,
            ServiceId = service.ServiceId,
            ServiceName = service.NameEn,
            Details = application.Details,
            Status = application.Status,
            Version = 1,
            UpdatedAtUtc = now
        });
        await _db.SaveChangesAsync(cancellationToken);
        return application;
    }

    public async Task ApplyIncomingAsync(CivicOperation operation, CancellationToken cancellationToken)
    {
        if (operation.Kind == CivicOperationKinds.AppointmentDecision)
        {
            var payload = JsonSerializer.Deserialize<AppointmentDecisionPayload>(operation.Payload)
                ?? throw new InvalidOperationException("Appointment decision was empty.");
            var appointment = await _db.Appointments.FirstOrDefaultAsync(item => item.AppointmentId == payload.AppointmentId, cancellationToken);
            if (appointment is null || appointment.Version > payload.Version)
            {
                return;
            }

            appointment.Status = payload.Status;
            appointment.StartsAtUtc = payload.StartsAtUtc;
            appointment.EndsAtUtc = payload.EndsAtUtc;
            appointment.Version = payload.Version;
            appointment.UpdatedAtUtc = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync(cancellationToken);
            await _realtime.NotifyAppointmentChangedAsync(appointment.CitizenUserId, appointment.AppointmentId, appointment.Status, cancellationToken);
        }
        else if (operation.Kind == CivicOperationKinds.ApplicationUpdate)
        {
            var payload = JsonSerializer.Deserialize<ServiceApplicationPayload>(operation.Payload)
                ?? throw new InvalidOperationException("Application update was empty.");
            var application = await _db.Applications.FirstOrDefaultAsync(item => item.ApplicationId == payload.ApplicationId, cancellationToken);
            if (application is null || application.Version >= payload.Version)
            {
                return;
            }

            application.Status = payload.Status;
            application.Version = payload.Version;
            application.UpdatedAtUtc = payload.UpdatedAtUtc;
            await _db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task<IReadOnlyList<(DateTimeOffset Start, int Capacity, int Taken)>> SlotsAsync(
        Guid officeId, DateOnly date, CancellationToken cancellationToken)
    {
        var hours = await _db.OfficeHours.AsNoTracking().Where(item => item.OfficeId == officeId).ToListAsync(cancellationToken);
        var closed = await _db.OfficeClosures.AsNoTracking().Where(item => item.OfficeId == officeId).Select(item => item.Date).ToListAsync(cancellationToken);
        var rule = hours.FirstOrDefault(item => item.DayOfWeek == (int)date.DayOfWeek);
        if (rule is null)
        {
            return [];
        }

        var slots = AppointmentSlots.Build(date, ToPayload(rule), closed);
        var starts = slots.Select(item => item.Start).ToList();
        var taken = await _db.Appointments.AsNoTracking()
            .Where(item => item.OfficeId == officeId && starts.Contains(item.StartsAtUtc)
                && (item.Status == "Requested" || item.Status == "Confirmed"))
            .GroupBy(item => item.StartsAtUtc)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        return slots.Select(slot => (slot.Start, rule.Capacity, taken.FirstOrDefault(item => item.Key == slot.Start)?.Count ?? 0)).ToList();
    }

    public async Task<IReadOnlyList<CalendarSlot>> CalendarAsync(Guid officeId, DateOnly date, CancellationToken cancellationToken)
    {
        var hours = await _db.OfficeHours.AsNoTracking().Where(item => item.OfficeId == officeId).ToListAsync(cancellationToken);
        var closure = await _db.OfficeClosures.AsNoTracking().FirstOrDefaultAsync(item => item.OfficeId == officeId && item.Date == date, cancellationToken);
        var rule = hours.FirstOrDefault(item => item.DayOfWeek == (int)date.DayOfWeek);
        if (rule is null && closure is null)
        {
            return [];
        }

        var hourPayload = rule is null
            ? new OfficeHourPayload { OfficeId = officeId, DayOfWeek = (int)date.DayOfWeek, IsClosed = true }
            : ToPayload(rule);

        var dayStart = LebanonTime.ToUtc(date, TimeOnly.MinValue);
        var counts = await _db.Appointments.AsNoTracking()
            .Where(item => item.OfficeId == officeId && item.StartsAtUtc >= dayStart && item.StartsAtUtc < dayStart.AddDays(1)
                && (item.Status == "Requested" || item.Status == "Confirmed"))
            .GroupBy(item => item.StartsAtUtc)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        var taken = counts.ToDictionary(item => item.Key, item => item.Count);
        return AppointmentCalendar.Describe(date, hourPayload, closure?.Reason, taken);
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
                : ToPayload(rule);
            var dayStart = LebanonTime.ToUtc(day, TimeOnly.MinValue);
            var taken = counts.Where(item => item.Key >= dayStart && item.Key < dayStart.AddDays(1))
                .ToDictionary(item => item.Key, item => item.Count);
            result[day] = AppointmentCalendar.Describe(day, payload, closure?.Reason, taken);
        }

        return result;
    }

    private async Task EnsureSlotIsOpenAsync(Guid officeId, DateTimeOffset startsAtUtc, Guid? ignoreId, CancellationToken cancellationToken)
    {
        var local = DateOnly.FromDateTime(LebanonTime.ToLocal(startsAtUtc));
        var slots = await SlotsAsync(officeId, local, cancellationToken);
        var match = slots.FirstOrDefault(item => item.Start == startsAtUtc);
        if (match.Start == default)
        {
            throw new InvalidOperationException("That time is outside the published office hours.");
        }

        var taken = await _db.Appointments.CountAsync(item =>
            item.OfficeId == officeId && item.StartsAtUtc == startsAtUtc && item.AppointmentId != ignoreId
            && (item.Status == "Requested" || item.Status == "Confirmed"), cancellationToken);
        if (taken >= match.Capacity)
        {
            throw new InvalidOperationException("That time is already fully booked.");
        }
    }

    private async Task<int> SlotMinutesAsync(Guid officeId, DateTimeOffset startsAtUtc, CancellationToken cancellationToken)
    {
        var day = (int)LebanonTime.ToLocal(startsAtUtc).DayOfWeek;
        var minutes = await _db.OfficeHours.AsNoTracking()
            .Where(item => item.OfficeId == officeId && item.DayOfWeek == day)
            .Select(item => item.SlotMinutes)
            .FirstOrDefaultAsync(cancellationToken);
        return minutes < 5 ? 30 : minutes;
    }

    private async Task<CitizenAppointment> OwnedAsync(Guid id, string userId, CancellationToken cancellationToken)
    {
        return await _db.Appointments.FirstOrDefaultAsync(item => item.AppointmentId == id && item.CitizenUserId == userId, cancellationToken)
            ?? throw new InvalidOperationException("Appointment was not found for this account.");
    }

    private static AppointmentRequestPayload RequestFrom(CitizenAppointment appointment, string action) => new()
    {
        AppointmentId = appointment.AppointmentId,
        Reference = appointment.Reference,
        CitizenUserId = appointment.CitizenUserId,
        ServiceId = appointment.ServiceId,
        ServiceName = appointment.ServiceName,
        OfficeId = appointment.OfficeId,
        StartsAtUtc = appointment.StartsAtUtc,
        EndsAtUtc = appointment.EndsAtUtc,
        Notes = appointment.Notes,
        Action = action,
        Version = appointment.Version
    };

    private static OfficeHourPayload ToPayload(PublicOfficeHour hour) => new()
    {
        OfficeId = hour.OfficeId,
        DayOfWeek = hour.DayOfWeek,
        IsClosed = hour.IsClosed,
        Opens = hour.Opens,
        Closes = hour.Closes,
        BreakStarts = hour.BreakStarts,
        BreakEnds = hour.BreakEnds,
        SlotMinutes = hour.SlotMinutes,
        Capacity = hour.Capacity
    };

    private void Queue(string kind, Guid subjectId, long version, object payload)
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
            RoutingKey = _rabbit.CitizenOperationRoutingKey,
            Payload = JsonSerializer.Serialize(operation),
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
    }
}