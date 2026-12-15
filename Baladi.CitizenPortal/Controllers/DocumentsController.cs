using System.Security.Claims;
using Baladi.CitizenPortal.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baladi.CitizenPortal.Controllers;

[Authorize]
public sealed class DocumentsController : Controller
{
    private readonly CitizenDbContext _db;

    public DocumentsController(CitizenDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        ViewBag.Payments = await _db.ServicePayments.AsNoTracking().Where(item => item.CitizenUserId == userId && item.Status == "Paid").ToListAsync(cancellationToken);
        ViewBag.Appointments = await _db.Appointments.AsNoTracking().Where(item => item.CitizenUserId == userId && item.Status == "Confirmed").ToListAsync(cancellationToken);
        return View();
    }
}