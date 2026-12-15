using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Security;
using Baladi.MunicipalityDesk.Services;
using Baladi.SharedContracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baladi.MunicipalityDesk.Controllers;

[Authorize(Roles = RoleNames.StaffAreaRoles)]
public sealed class AppointmentsController : Controller
{
    private readonly MunicipalityDbContext _db;
    private readonly DeskOperationsService _operations;

    public AppointmentsController(MunicipalityDbContext db, DeskOperationsService operations)
    {
        _db = db;
        _operations = operations;
    }

    [HttpGet]
    public async Task<IActionResult> Index(Guid? officeId, Guid? serviceId, DateOnly? date, string? view, string? status, CancellationToken cancellationToken)
    {
        var offices = await _db.Offices.AsNoTracking().Where(item => item.IsActive).ToListAsync(cancellationToken);
        var services = await _db.MunicipalServices.AsNoTracking().Where(item => item.IsActive).OrderBy(item => item.SortOrder).ToListAsync(cancellationToken);
        var selectedDate = date ?? DateOnly.FromDateTime(LebanonTime.ToLocal(DateTimeOffset.UtcNow));
        var mode = view is "week" or "month" ? view : "day";
        var selectedOffice = officeId ?? offices.FirstOrDefault()?.OfficeId;
        IReadOnlyDictionary<DateOnly, IReadOnlyList<CalendarSlot>> days = new Dictionary<DateOnly, IReadOnlyList<CalendarSlot>>();
        if (selectedOffice is Guid office)
        {
            var (start, end) = mode switch
            {
                "week" => (selectedDate.AddDays(-(int)selectedDate.DayOfWeek), selectedDate.AddDays(6 - (int)selectedDate.DayOfWeek)),
                "month" => (new DateOnly(selectedDate.Year, selectedDate.Month, 1), new DateOnly(selectedDate.Year, selectedDate.Month, DateTime.DaysInMonth(selectedDate.Year, selectedDate.Month))),
                _ => (selectedDate, selectedDate)
            };
            days = await _operations.RangeAsync(office, start, end, cancellationToken);
        }

        var appointments = _db.Appointments.AsNoTracking().AsQueryable();
        if (selectedOffice is Guid filterOffice) appointments = appointments.Where(item => item.OfficeId == filterOffice);
        if (serviceId is Guid filterService) appointments = appointments.Where(item => item.ServiceId == filterService);
        if (!string.IsNullOrWhiteSpace(status)) appointments = appointments.Where(item => item.Status == status);
        ViewBag.Offices = offices;
        ViewBag.Services = services;
        ViewBag.OfficeId = selectedOffice;
        ViewBag.ServiceId = serviceId;
        ViewBag.Date = selectedDate;
        ViewBag.View = mode;
        ViewBag.Status = status;
        ViewBag.Days = days;
        return View(await appointments.OrderBy(item => item.StartsAtUtc).Take(80).ToListAsync(cancellationToken));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = RoleNames.Admin + "," + RoleNames.Manager)]
    public async Task<IActionResult> Status(Guid id, string status, CancellationToken cancellationToken)
    {
        try { await _operations.SetAppointmentStatusAsync(id, status, null, cancellationToken); }
        catch (InvalidOperationException exception) { TempData["Error"] = exception.Message; }
        return RedirectToAction(nameof(Index));
    }
}