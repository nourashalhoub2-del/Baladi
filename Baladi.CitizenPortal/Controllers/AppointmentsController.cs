using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Services;
using Baladi.CitizenPortal.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace Baladi.CitizenPortal.Controllers;
[Authorize]
public sealed class AppointmentsController(CitizenDbContext db, CitizenAppointmentService appointments) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken token)
    {
        var user = User.FindFirstValue(ClaimTypes.NameIdentifier); if (user is null) return Challenge();
        return View(await db.Appointments.AsNoTracking().Where(x => x.CitizenUserId == user).OrderByDescending(x => x.CreatedAtUtc).ToListAsync(token));
    }
    [HttpGet]
    public IActionResult Create()
    {
        var user = User.FindFirstValue(ClaimTypes.NameIdentifier); if (user is null) return Challenge();
        return View(new RequestAppointmentViewModel { SubmissionToken = appointments.FormToken(user) });
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(RequestAppointmentViewModel model, CancellationToken token)
    {
        var user = User.FindFirstValue(ClaimTypes.NameIdentifier); if (user is null) return Challenge();
        if (ModelState.IsValid)
        {
            try
            {
                var id = await appointments.RequestAsync(user, model, token);
                TempData["SuccessMessage"] = "Appointment request saved. Wait for municipality confirmation before attending.";
                return RedirectToAction(nameof(Details), new { id });
            }
            catch (KeyNotFoundException) { return Challenge(); }
            catch (ValidationException ex) { ModelState.AddModelError("", ex.Message); }
            catch (DbUpdateException) { ModelState.AddModelError("", "Could not save. Check My appointments before retrying the same form."); }
        }
        return View(model);
    }
    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken token)
    {
        var user = User.FindFirstValue(ClaimTypes.NameIdentifier); if (user is null) return Challenge();
        var item = await appointments.OwnAsync(user, id, token);
        return item is null ? NotFound() : View(item);
    }
}
