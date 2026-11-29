using Baladi.CitizenPortal.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baladi.CitizenPortal.Controllers;

[AllowAnonymous]
public sealed class LocationsController : Controller
{
    private readonly CitizenDbContext _db;

    public LocationsController(CitizenDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        ViewBag.Hours = await _db.OfficeHours.AsNoTracking().ToListAsync(cancellationToken);
        return View(await _db.Offices.AsNoTracking().Where(item => item.IsActive).ToListAsync(cancellationToken));
    }
}