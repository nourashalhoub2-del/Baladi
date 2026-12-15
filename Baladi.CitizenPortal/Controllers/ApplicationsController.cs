using System.Security.Claims;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baladi.CitizenPortal.Controllers;

[Authorize]
public sealed class ApplicationsController : Controller
{
    private readonly CitizenDbContext _db;
    private readonly CitizenRequestService _requests;

    public ApplicationsController(CitizenDbContext db, CitizenRequestService requests)
    {
        _db = db;
        _requests = requests;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        ViewBag.Services = await _db.PublicServices.AsNoTracking().Where(item => item.IsActive).OrderBy(item => item.SortOrder).ToListAsync(cancellationToken);
        var items = await _db.Applications.AsNoTracking().Where(item => item.CitizenUserId == userId).OrderByDescending(item => item.UpdatedAtUtc).ToListAsync(cancellationToken);
        return View(items);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Guid serviceId, string details, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        try
        {
            await _requests.ApplyAsync(userId, serviceId, details, cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            TempData["ApplicationError"] = exception.Message;
        }

        return RedirectToAction(nameof(Index));
    }
}