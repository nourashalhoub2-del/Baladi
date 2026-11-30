using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Security;
using Baladi.MunicipalityDesk.Services;
using Baladi.MunicipalityDesk.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
namespace Baladi.MunicipalityDesk.Controllers;
[Authorize(Roles = RoleNames.StaffAreaRoles)]
public sealed class TaxesController(MunicipalityDbContext db, MunicipalBillingService billing) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken token) => View(new MunicipalBillingIndexViewModel
    {
        Charges = await db.TaxCharges.AsNoTracking().OrderByDescending(x => x.IssuedAtUtc).ToListAsync(token),
        Citizens = await db.BillingAccounts.AsNoTracking().OrderBy(x => x.FullName).ToListAsync(token)
    });
    [HttpGet, Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> Issue(CancellationToken token)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (actor is null) return Challenge();
        var model = new IssueTaxChargeViewModel { SubmissionToken = billing.IssueToken(actor) };
        await FillAsync(model, token); return View(model);
    }
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> Issue(IssueTaxChargeViewModel model, CancellationToken token)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (actor is null) return Challenge();
        if (ModelState.IsValid)
        {
            try
            {
                var id = await billing.IssueAsync(model, actor, token);
                TempData["SuccessMessage"] = "Charge issued. Delivery to the citizen is pending synchronization.";
                return RedirectToAction(nameof(Details), new { id });
            }
            catch (ValidationException ex) { ModelState.AddModelError("", ex.Message); }
            catch (DbUpdateException) { ModelState.AddModelError("", "Could not save. Refresh the charge list before retrying this form."); }
        }
        await FillAsync(model, token); return View(model);
    }
    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken token)
    {
        var c = await db.TaxCharges.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, token);
        if (c is null) return NotFound();
        return View(new MunicipalChargeDetailsViewModel
        {
            Charge = c,
            IssuedByName = await db.Users.Where(x => x.Id == c.IssuedByStaffId).Select(x => x.FullName).SingleOrDefaultAsync(token) ?? "Former municipal staff",
            VoidedByName = c.VoidedByStaffId is null ? null : await db.Users.Where(x => x.Id == c.VoidedByStaffId).Select(x => x.FullName).SingleOrDefaultAsync(token) ?? "Former municipal staff",
            Citizen = await db.BillingAccounts.AsNoTracking().SingleAsync(x => x.Id == c.BillingAccountId, token),
            Payments = await db.TaxPayments.AsNoTracking().Where(x => x.ChargeId == id).OrderByDescending(x => x.AttemptedAtUtc).ToListAsync(token),
            VoidForm = new VoidTaxChargeViewModel { ExpectedVersion = c.Version }
        });
    }
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Admin,Manager")]
    public async Task<IActionResult> Void(Guid id, [Bind(Prefix = "VoidForm")] VoidTaxChargeViewModel model, CancellationToken token)
    {
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (actor is null) return Challenge();
        if (!ModelState.IsValid) { TempData["WarningMessage"] = "Enter a void reason (maximum 200 characters)."; return RedirectToAction(nameof(Details), new { id }); }
        try { await billing.VoidAsync(id, model, actor, token); TempData["SuccessMessage"] = "Charge voided; citizen synchronization pending."; }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (ValidationException ex) { TempData["WarningMessage"] = ex.Message; }
        catch (DbUpdateException) { TempData["WarningMessage"] = "Charge changed or could not be saved. Review the current state before retrying."; }
        return RedirectToAction(nameof(Details), new { id });
    }
    private async Task FillAsync(IssueTaxChargeViewModel model, CancellationToken token)
        => model.Citizens = await db.BillingAccounts.AsNoTracking().OrderBy(x => x.FullName)
            .Select(x => new SelectListItem(x.FullName + " (" + x.Email + ")", x.Id.ToString())).ToListAsync(token);
}
