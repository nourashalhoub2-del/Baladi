using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Security;
using Baladi.MunicipalityDesk.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baladi.MunicipalityDesk.Controllers;

[Authorize(Roles = RoleNames.StaffAreaRoles)]
public sealed class OfficesController : Controller
{
    private readonly MunicipalityDbContext _db;
    private readonly DeskOperationsService _operations;

    public OfficesController(MunicipalityDbContext db, DeskOperationsService operations)
    {
        _db = db;
        _operations = operations;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        ViewBag.Offices = await _db.Offices.AsNoTracking().ToListAsync(cancellationToken);
        ViewBag.Hours = await _db.OfficeHours.AsNoTracking().OrderBy(item => item.DayOfWeek).ToListAsync(cancellationToken);
        ViewBag.Closures = await _db.OfficeClosures.AsNoTracking().OrderBy(item => item.Date).ToListAsync(cancellationToken);
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = RoleNames.Admin + "," + RoleNames.Manager)]
    public async Task<IActionResult> SaveHour(Guid hourId, bool isClosed, string opens, string closes, string? breakStarts, string? breakEnds, int slotMinutes, int capacity, CancellationToken cancellationToken)
    {
        var hour = await _db.OfficeHours.FirstOrDefaultAsync(item => item.HourId == hourId, cancellationToken);
        if (hour is null) return NotFound();
        hour.IsClosed = isClosed;
        hour.Opens = opens;
        hour.Closes = closes;
        hour.BreakStarts = string.IsNullOrWhiteSpace(breakStarts) ? null : breakStarts;
        hour.BreakEnds = string.IsNullOrWhiteSpace(breakEnds) ? null : breakEnds;
        hour.SlotMinutes = Math.Clamp(slotMinutes, 5, 240);
        hour.Capacity = Math.Clamp(capacity, 1, 20);
        await _db.SaveChangesAsync(cancellationToken);
        await _operations.PublishScheduleAsync(cancellationToken);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = RoleNames.Admin + "," + RoleNames.Manager)]
    public async Task<IActionResult> CloseDay(Guid officeId, DateOnly date, string reason, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason)) reason = "Closed";
        _db.OfficeClosures.Add(new Models.MunicipalOfficeClosure
        {
            ClosureId = Guid.NewGuid(),
            OfficeId = officeId,
            Date = date,
            Reason = reason.Trim()
        });
        await _db.SaveChangesAsync(cancellationToken);
        await _operations.PublishScheduleAsync(cancellationToken);
        return RedirectToAction(nameof(Index));
    }
}