using System.Security.Claims;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Services;
using Baladi.SharedContracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baladi.CitizenPortal.Controllers;

[Authorize]
public sealed class AppointmentsController : Controller
{
    private readonly CitizenDbContext _db;
    private readonly CitizenRequestService _requests;

    public AppointmentsController(CitizenDbContext db, CitizenRequestService requests)
    {
        _db = db;
        _requests = requests;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var items = await _db.Appointments.AsNoTracking().Where(item => item.CitizenUserId == userId)
            .OrderByDescending(item => item.StartsAtUtc).ToListAsync(cancellationToken);
        return View(items);
    }

    [HttpGet]
    public async Task<IActionResult> Book(Guid? serviceId, Guid? officeId, DateOnly? date, string? view, CancellationToken cancellationToken)
    {
        var services = await _db.PublicServices.AsNoTracking().Where(item => item.IsActive && item.RequiresAppointment).OrderBy(item => item.SortOrder).ToListAsync(cancellationToken);
        var offices = await _db.Offices.AsNoTracking().Where(item => item.IsActive).ToListAsync(cancellationToken);
        var selectedDate = date ?? DateOnly.FromDateTime(LebanonTime.ToLocal(DateTimeOffset.UtcNow).AddDays(1));
        var mode = view is "week" or "month" ? view : "day";
        var selectedOffice = officeId ?? offices.FirstOrDefault()?.OfficeId;
        var selectedService = serviceId ?? services.FirstOrDefault()?.ServiceId;
        IReadOnlyDictionary<DateOnly, IReadOnlyList<CalendarSlot>> days = new Dictionary<DateOnly, IReadOnlyList<CalendarSlot>>();
        if (selectedOffice is Guid office)
        {
            var (start, end) = mode switch
            {
                "week" => (selectedDate.AddDays(-(int)selectedDate.DayOfWeek), selectedDate.AddDays(6 - (int)selectedDate.DayOfWeek)),
                "month" => (new DateOnly(selectedDate.Year, selectedDate.Month, 1), new DateOnly(selectedDate.Year, selectedDate.Month, DateTime.DaysInMonth(selectedDate.Year, selectedDate.Month))),
                _ => (selectedDate, selectedDate)
            };
            days = await _requests.RangeAsync(office, start, end, cancellationToken);
        }

        ViewBag.Services = services;
        ViewBag.Offices = offices;
        ViewBag.ServiceId = selectedService;
        ViewBag.OfficeId = selectedOffice;
        ViewBag.Date = selectedDate;
        ViewBag.View = mode;
        ViewBag.Days = days;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Book(Guid serviceId, Guid officeId, DateTimeOffset startsAtUtc, string? notes, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        try
        {
            var appointment = await _requests.BookAsync(userId, User.Identity?.Name, serviceId, officeId, startsAtUtc, notes, cancellationToken);
            return RedirectToAction(nameof(Details), new { id = appointment.AppointmentId });
        }
        catch (InvalidOperationException exception)
        {
            TempData["AppointmentError"] = exception.Message;
            return RedirectToAction(nameof(Book), new { serviceId, officeId });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var item = await _db.Appointments.AsNoTracking().FirstOrDefaultAsync(appointment => appointment.AppointmentId == id && appointment.CitizenUserId == userId, cancellationToken);
        return item is null ? NotFound() : View(item);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        try { await _requests.CancelAsync(id, userId, cancellationToken); }
        catch (InvalidOperationException exception) { TempData["AppointmentError"] = exception.Message; }
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reschedule(Guid id, DateTimeOffset startsAtUtc, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        try { await _requests.RescheduleAsync(id, userId, startsAtUtc, cancellationToken); }
        catch (InvalidOperationException exception) { TempData["AppointmentError"] = exception.Message; }
        return RedirectToAction(nameof(Details), new { id });
    }
}