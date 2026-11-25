using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.ViewModels;
using Baladi.MunicipalityDesk.Security;
using Baladi.SharedContracts.Appointments;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
namespace Baladi.MunicipalityDesk.Services;
public sealed class MunicipalAppointmentService(MunicipalityDbContext db)
{
    public async Task<string> ReceiveAsync(AppointmentRequested m, CancellationToken token = default)
    {
        AppointmentRules.Id(m.MessageId); AppointmentRules.Id(m.AggregateId);
        AppointmentRules.Text(m.FullName, 200); AppointmentRules.Text(m.Email, 256); AppointmentRules.Text(m.Purpose, 500);
        if (m.CreatedAtUtc == default || m.CreatedAtUtc.Offset != TimeSpan.Zero || m.CreatedAtUtc > DateTimeOffset.UtcNow.AddMinutes(5))
            throw new ValidationException("Invalid request creation time.");
        // Offline deliveries may arrive after the requested visit; preserve them for staff to reschedule.
        AppointmentRules.ValidateSlot(m.PreferredAtUtc, m.CreatedAtUtc);
        var item = await db.Appointments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == m.AggregateId, token);
        if (item is not null)
        {
            if (item.FullName != m.FullName || item.Email != m.Email || item.Purpose != m.Purpose
                || item.PreferredAtUtc != m.PreferredAtUtc || item.CreatedAtUtc != m.CreatedAtUtc)
                throw new ValidationException("Conflicting appointment request.");
            return "Duplicate";
        }
        db.Appointments.Add(new MunicipalAppointment { Id = m.AggregateId, Reference = "BAL-APT-" + m.AggregateId.ToString("N"),
            FullName = m.FullName, Email = m.Email, Purpose = m.Purpose, PreferredAtUtc = m.PreferredAtUtc, CreatedAtUtc = m.CreatedAtUtc });
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateException ex) { throw new DbUpdateConcurrencyException("Retry duplicate request with fresh state.", ex); }
        return "Received";
    }
    public async Task FillAsync(DecideAppointmentViewModel model, Guid id, CancellationToken token = default)
    {
        model.Appointment = await db.Appointments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, token) ?? throw new KeyNotFoundException();
        var now = DateTimeOffset.UtcNow;
        model.Employees = await db.Users.AsNoTracking().Where(x => (x.LockoutEnd == null || x.LockoutEnd <= now)
            && db.UserRoles.Any(ur => ur.UserId == x.Id && db.Roles.Any(r => r.Id == ur.RoleId
                && (r.Name == RoleNames.Admin || r.Name == RoleNames.Manager || r.Name == RoleNames.Staff))))
            .OrderBy(x => x.FullName).Select(x => new SelectListItem(x.FullName, x.Id)).ToListAsync(token);
    }
    public async Task DecideAsync(Guid id, DecideAppointmentViewModel model, string actor, CancellationToken token = default)
    {
        Validator.ValidateObject(model, new ValidationContext(model), true);
        var item = await db.Appointments.SingleOrDefaultAsync(x => x.Id == id, token) ?? throw new KeyNotFoundException();
        if (item.Version != model.ExpectedVersion || item.Version == long.MaxValue) throw new DbUpdateConcurrencyException("Appointment changed; reload before saving.");
        if (item.Status == AppointmentStatus.Rejected) throw new ValidationException("Rejected requests cannot be changed. The citizen can submit a new request.");
        if (model.Decision == AppointmentDecision.Approve && item.Status != AppointmentStatus.Submitted)
            throw new ValidationException("Use reschedule to change an already confirmed visit.");
        DateTimeOffset? scheduled = null;
        StaffUser? employee = null;
        if (model.Decision != AppointmentDecision.Reject)
        {
            scheduled = model.Decision == AppointmentDecision.Approve ? item.PreferredAtUtc
                : model.ScheduledAtUtc.HasValue ? AppointmentRules.Utc(model.ScheduledAtUtc.Value) : null;
            if (scheduled is null) throw new ValidationException("Enter a new visit time to reschedule.");
            AppointmentRules.ValidateSlot(scheduled.Value, DateTimeOffset.UtcNow);
            employee = await db.Users.SingleOrDefaultAsync(x => x.Id == model.AssignedStaffId, token);
            if (employee is null || employee.LockoutEnd > DateTimeOffset.UtcNow
                || !await db.UserRoles.AnyAsync(ur => ur.UserId == employee.Id && db.Roles.Any(r => r.Id == ur.RoleId
                    && (r.Name == RoleNames.Admin || r.Name == RoleNames.Manager || r.Name == RoleNames.Staff)), token))
                throw new ValidationException("Choose an available municipal employee.");
            if (await db.Appointments.AnyAsync(x => x.Id != id && x.ReservesSlot && x.AssignedStaffId == employee.Id
                && x.ScheduledAtUtc == scheduled, token)) throw new ValidationException("Employee already has an appointment in this 30-minute slot.");
        }
        item.Status = model.Decision switch { AppointmentDecision.Approve => AppointmentStatus.Approved,
            AppointmentDecision.Reschedule => AppointmentStatus.Rescheduled, _ => AppointmentStatus.Rejected };
        item.ScheduledAtUtc = scheduled; item.AssignedStaffId = employee?.Id; item.AssignedStaffName = employee?.FullName;
        item.ReservesSlot = scheduled.HasValue; item.DecisionNote = model.Note.Trim(); item.DecisionByStaffId = actor;
        item.Version++; item.UpdatedAtUtc = DateTimeOffset.UtcNow;
        var m = new AppointmentChanged(Guid.NewGuid(), id, item.Status, scheduled, item.AssignedStaffName,
            item.DecisionNote, item.Version, item.UpdatedAtUtc.Value);
        db.OutboxMessages.Add(new OutboxMessage { MessageId = m.MessageId, MessageType = nameof(AppointmentChanged),
            RoutingKey = AppointmentRoutes.Changed, Payload = JsonSerializer.Serialize(m), CreatedAtUtc = m.UpdatedAtUtc });
        // Unique reserved staff/slot index also protects two different requests racing for one slot.
        await db.SaveChangesAsync(token);
    }
}
