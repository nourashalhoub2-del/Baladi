using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Services;
using Baladi.CitizenPortal.ViewModels;
using Baladi.SharedContracts.Finance;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace Baladi.CitizenPortal.Controllers;
[Authorize]
public sealed class BillingController(CitizenDbContext db, CitizenBillingService billing) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken token)
    {
        var user = User.FindFirstValue(ClaimTypes.NameIdentifier); if (user is null) return Challenge();
        var account = await db.BillingAccounts.AsNoTracking().SingleOrDefaultAsync(x => x.CitizenUserId == user, token);
        return View(new BillingIndexViewModel
        {
            Account = account, Charges = account is null ? [] : await db.TaxCharges.AsNoTracking()
                .Where(x => x.BillingAccountId == account.Id).OrderByDescending(x => x.IssuedAtUtc).ToListAsync(token)
        });
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Activate(CancellationToken token)
    {
        var user = User.FindFirstValue(ClaimTypes.NameIdentifier); if (user is null) return Challenge();
        try { await billing.ActivateAsync(user, token); TempData["SuccessMessage"] = "Billing profile activated. The municipality can issue charges after synchronization."; }
        catch (ValidationException ex) { TempData["WarningMessage"] = ex.Message; }
        catch (DbUpdateException) { TempData["WarningMessage"] = "Could not save. Refresh to check whether your profile is already active."; }
        return RedirectToAction(nameof(Index));
    }
    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken token)
    {
        var user = User.FindFirstValue(ClaimTypes.NameIdentifier); if (user is null) return Challenge();
        var c = await billing.OwnChargeAsync(user, id, token); if (c is null) return NotFound();
        return View(new BillingDetailsViewModel { Charge = c, Payments = await db.TaxPayments.AsNoTracking()
            .Where(x => x.ChargeId == id).OrderByDescending(x => x.AttemptedAtUtc).ToListAsync(token) });
    }
    [HttpGet]
    public async Task<IActionResult> Pay(Guid id, CancellationToken token)
    {
        var user = User.FindFirstValue(ClaimTypes.NameIdentifier); if (user is null) return Challenge();
        var c = await billing.OwnChargeAsync(user, id, token); if (c is null) return NotFound();
        if (c.Status != ChargeStatus.Unpaid || c.PendingPaymentId is not null) return RedirectToAction(nameof(Details), new { id });
        return View(new PayTaxViewModel { Charge = c, PaymentToken = billing.PaymentToken(user, id) });
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Pay(Guid id, PayTaxViewModel model, CancellationToken token)
    {
        var user = User.FindFirstValue(ClaimTypes.NameIdentifier); if (user is null) return Challenge();
        model.Charge = await billing.OwnChargeAsync(user, id, token); if (model.Charge is null) return NotFound();
        if (ModelState.IsValid)
        {
            try
            {
                await billing.PayAsync(user, id, model, token);
                TempData["SuccessMessage"] = "Simulation submitted. Wait for municipality confirmation; no real money was charged.";
                return RedirectToAction(nameof(Details), new { id });
            }
            catch (KeyNotFoundException) { return NotFound(); }
            catch (ValidationException ex) { ModelState.AddModelError("", ex.Message); }
            catch (DbUpdateException) { ModelState.AddModelError("", "Could not save or another payment is pending. Refresh the charge before retrying."); }
        }
        return View(model);
    }
}
