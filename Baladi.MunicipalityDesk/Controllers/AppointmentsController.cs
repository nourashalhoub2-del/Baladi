using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Security;
using Baladi.MunicipalityDesk.Services;
using Baladi.MunicipalityDesk.ViewModels;
using Baladi.SharedContracts.Appointments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace Baladi.MunicipalityDesk.Controllers;
[Authorize(Roles = RoleNames.StaffAreaRoles)]
public sealed class AppointmentsController(MunicipalityDbContext db, MunicipalAppointmentService appointments) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken token, AppointmentStatus? status = null)
    {
        var query = db.Appointments.AsNoTracking();
        if (status.HasValue) query = query.Where(x => x.Status == status.Value);
        return View(await query.OrderByDescending(x => x.CreatedAtUtc).ToListAsync(token));
    }
    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken token)
    {
        var item = await db.Appointments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, token);
        return item is null ? NotFound() : View(item);
    }
    [HttpGet]
    public async Task<IActionResult> Decide(Guid id, CancellationToken token)
    {
        var model = new DecideAppointmentViewModel();
        try { await appointments.FillAsync(model, id, token); }
        catch (KeyNotFoundException) { return NotFound(); }
        model.ExpectedVersion = model.Appointment!.Version;
        model.AssignedStaffId = model.Appointment.AssignedStaffId ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        model.ScheduledAtUtc = model.Appointment.ScheduledAtUtc?.UtcDateTime ?? model.Appointment.PreferredAtUtc.UtcDateTime;
        model.Decision = model.Appointment.Status == AppointmentStatus.Submitted ? AppointmentDecision.Approve : AppointmentDecision.Reschedule;
        return View(model);
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Decide(Guid id, DecideAppointmentViewModel model, CancellationToken token)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier); if (actor is null) return Challenge();
        if (ModelState.IsValid)
        {
            try
            {
                await appointments.DecideAsync(id, model, actor, token);
                TempData["SuccessMessage"] = "Decision saved. Citizen confirmation is pending synchronization.";
                return RedirectToAction(nameof(Details), new { id });
            }
            catch (KeyNotFoundException) { return NotFound(); }
            catch (ValidationException ex) { ModelState.AddModelError("", ex.Message); }
            catch (DbUpdateConcurrencyException) { ModelState.AddModelError("", "Another user changed this request. Reload before saving again."); }
            catch (DbUpdateException) { ModelState.AddModelError("", "The employee's slot may have been booked by another user, or saving failed. Reload and choose an available time."); }
        }
        try { await appointments.FillAsync(model, id, token); }
        catch (KeyNotFoundException) { return NotFound(); }
        return View(model);
    }
}
