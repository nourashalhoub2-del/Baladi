using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Json;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Models;
using Baladi.CitizenPortal.ViewModels;
using Baladi.SharedContracts.Appointments;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
namespace Baladi.CitizenPortal.Services;
public sealed class CitizenAppointmentService(CitizenDbContext db, IDataProtectionProvider protection)
{
    private readonly IDataProtector _tokens = protection.CreateProtector("Baladi.AppointmentRequest.v1");
    public string FormToken(string user) => _tokens.Protect(JsonSerializer.Serialize(new[] { user, Guid.NewGuid().ToString() }));
    public Task<MunicipalAppointment?> OwnAsync(string user, Guid id, CancellationToken token = default)
        => db.Appointments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.CitizenUserId == user, token);
    public async Task<Guid> RequestAsync(string user, RequestAppointmentViewModel model, CancellationToken token = default)
    {
        Validator.ValidateObject(model, new ValidationContext(model), true);
        Guid id;
        try
        {
            var parts = JsonSerializer.Deserialize<string[]>(_tokens.Unprotect(model.SubmissionToken));
            if (parts is null || parts.Length != 2 || parts[0] != user) throw new FormatException();
            id = Guid.Parse(parts[1]); AppointmentRules.Id(id);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException)
        { throw new ValidationException("Invalid appointment form. Open a new request form."); }
        var existing = await db.Appointments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, token);
        if (existing is not null)
        {
            if (existing.CitizenUserId != user) throw new ValidationException("Invalid request owner.");
            return id;
        }
        var citizen = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == user, token) ?? throw new KeyNotFoundException();
        var now = DateTimeOffset.UtcNow;
        var preferred = AppointmentRules.Utc(model.PreferredAtUtc!.Value);
        AppointmentRules.ValidateSlot(preferred, now);
        AppointmentRules.Text(citizen.FullName, 200); AppointmentRules.Text(citizen.Email, 256);
        var item = new MunicipalAppointment { Id = id, Reference = "BAL-APT-" + id.ToString("N"), CitizenUserId = user,
            FullName = citizen.FullName, Email = citizen.Email!, Purpose = model.Purpose.Trim(), PreferredAtUtc = preferred, CreatedAtUtc = now };
        db.Appointments.Add(item);
        var m = new AppointmentRequested(id, id, item.FullName, item.Email, item.Purpose, preferred, now);
        db.OutboxMessages.Add(new OutboxMessage { MessageId = id, MessageType = nameof(AppointmentRequested), RoutingKey = AppointmentRoutes.Requested,
            Payload = JsonSerializer.Serialize(m), CreatedAtUtc = now });
        await db.SaveChangesAsync(token); return id;
    }
    public async Task<string> ReceiveAsync(AppointmentChanged m, CancellationToken token = default)
    {
        AppointmentRules.Id(m.MessageId); AppointmentRules.Id(m.AggregateId); AppointmentRules.Text(m.DecisionNote, 500);
        if (m.Version < 1 || !Enum.IsDefined(m.AppointmentStatus) || m.AppointmentStatus == AppointmentStatus.Submitted
            || m.UpdatedAtUtc == default || m.UpdatedAtUtc.Offset != TimeSpan.Zero || m.UpdatedAtUtc > DateTimeOffset.UtcNow.AddMinutes(5))
            throw new ValidationException("Invalid appointment decision.");
        if (m.AppointmentStatus is AppointmentStatus.Approved or AppointmentStatus.Rescheduled)
        {
            if (m.ScheduledAtUtc is null) throw new ValidationException("A confirmed visit needs a schedule.");
            AppointmentRules.ValidateSlot(m.ScheduledAtUtc.Value, m.UpdatedAtUtc);
            AppointmentRules.Text(m.AssignedStaffName, 200);
        }
        else if (m.ScheduledAtUtc is not null) throw new ValidationException("A rejected visit cannot reserve a time.");
        var item = await db.Appointments.SingleOrDefaultAsync(x => x.Id == m.AggregateId, token)
            ?? throw new InvalidOperationException("Appointment request missing; retry decision.");
        if (m.UpdatedAtUtc < item.CreatedAtUtc) throw new ValidationException("Decision precedes request.");
        if (m.Version < item.Version) return "Outdated";
        if (m.Version == item.Version)
        {
            if (item.Status != m.AppointmentStatus || item.ScheduledAtUtc != m.ScheduledAtUtc || item.DecisionNote != m.DecisionNote
                || item.AssignedStaffName != m.AssignedStaffName || item.UpdatedAtUtc != m.UpdatedAtUtc)
                throw new ValidationException("Conflicting appointment version.");
            return "Duplicate";
        }
        if (item.Status == AppointmentStatus.Rejected && m.AppointmentStatus != AppointmentStatus.Rejected)
            throw new ValidationException("Rejected appointment cannot reopen.");
        item.Status = m.AppointmentStatus; item.Version = m.Version; item.ScheduledAtUtc = m.ScheduledAtUtc;
        item.AssignedStaffName = m.AssignedStaffName; item.DecisionNote = m.DecisionNote; item.UpdatedAtUtc = m.UpdatedAtUtc;
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateException ex) { throw new DbUpdateConcurrencyException("Retry appointment update with fresh state.", ex); }
        return "Applied";
    }
}
