using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Security;
using Baladi.MunicipalityDesk.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baladi.MunicipalityDesk.Controllers;

[Authorize(Roles = RoleNames.StaffAreaRoles)]
public sealed class ApplicationsController : Controller
{
    private readonly MunicipalityDbContext _db;
    private readonly DeskOperationsService _operations;

    public ApplicationsController(MunicipalityDbContext db, DeskOperationsService operations)
    {
        _db = db;
        _operations = operations;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(await _db.Applications.AsNoTracking().OrderByDescending(item => item.UpdatedAtUtc).ToListAsync(cancellationToken));

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = RoleNames.Admin + "," + RoleNames.Manager)]
    public async Task<IActionResult> Status(Guid id, string status, CancellationToken cancellationToken)
    {
        try { await _operations.SetApplicationStatusAsync(id, status, cancellationToken); }
        catch (InvalidOperationException exception) { TempData["Error"] = exception.Message; }
        return RedirectToAction(nameof(Index));
    }
}