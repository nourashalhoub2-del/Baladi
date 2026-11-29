using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baladi.MunicipalityDesk.Controllers;

[Authorize(Roles = RoleNames.StaffAreaRoles)]
public sealed class PaymentsController : Controller
{
    private readonly MunicipalityDbContext _db;

    public PaymentsController(MunicipalityDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> Index(string? status, CancellationToken cancellationToken)
    {
        var query = _db.Payments.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(item => item.Status == status);
        ViewBag.Status = status;
        ViewBag.Issued = await _db.Payments.CountAsync(item => item.Status == "Issued", cancellationToken);
        ViewBag.Paid = await _db.Payments.CountAsync(item => item.Status == "Paid", cancellationToken);
        ViewBag.Failed = await _db.Payments.CountAsync(item => item.Status == "Declined" || item.Status == "Cancelled", cancellationToken);
        ViewBag.Revenue = await _db.Payments.Where(item => item.Status == "Paid").SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
        return View(await query.OrderByDescending(item => item.UpdatedAtUtc).ToListAsync(cancellationToken));
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        var payment = await _db.Payments.AsNoTracking().FirstOrDefaultAsync(item => item.PaymentId == id, cancellationToken);
        return payment is null ? NotFound() : View(payment);
    }
}