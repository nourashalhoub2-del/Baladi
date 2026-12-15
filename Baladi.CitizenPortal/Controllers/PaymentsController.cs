using System.Security.Claims;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Services;
using Baladi.CitizenPortal.Services.Payments;
using Baladi.SharedContracts.Messages;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baladi.CitizenPortal.Controllers;

[Authorize]
public sealed class PaymentsController : Controller
{
    private readonly ISandboxPaymentService _payments;
    private readonly CitizenDbContext _db;
    private readonly IMunicipalPaymentProvider _municipal;
    private readonly ITaxPaymentProvider _tax;
    private readonly IElectricityPaymentProvider _electricity;
    private readonly IWaterPaymentProvider _water;

    public PaymentsController(ISandboxPaymentService payments, CitizenDbContext db,
        IMunicipalPaymentProvider municipal, ITaxPaymentProvider tax,
        IElectricityPaymentProvider electricity, IWaterPaymentProvider water)
    {
        _payments = payments;
        _db = db;
        _municipal = municipal;
        _tax = tax;
        _electricity = electricity;
        _water = water;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var citizenUserId = UserId();
        if (citizenUserId is null) return Challenge();
        ViewBag.Services = await _db.PublicServices.AsNoTracking().Where(item => item.IsActive && item.FeeAmount != null).OrderBy(item => item.SortOrder).ToListAsync(cancellationToken);
        ViewBag.Municipal = _municipal;
        ViewBag.Tax = _tax;
        ViewBag.Electricity = _electricity;
        ViewBag.Water = _water;
        return View(await _payments.ListForCitizenAsync(citizenUserId, cancellationToken));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Inquire(string category, string reference, CancellationToken cancellationToken)
    {
        var citizenUserId = UserId();
        if (citizenUserId is null) return Challenge();
        PaymentInquiry inquiry = category switch
        {
            PaymentCategories.Tax => _tax.Inquire(reference),
            PaymentCategories.Electricity => _electricity.Inquire(reference),
            PaymentCategories.Water => _water.Inquire(reference),
            _ => new PaymentInquiry(false, PaymentProviderModes.Unavailable, "Choose a configured payment category.", null, null, null)
        };
        if (!inquiry.Found || inquiry.Amount is null || inquiry.Currency is null)
        {
            TempData["PaymentError"] = inquiry.Message;
            return RedirectToAction(nameof(Index));
        }

        var payment = await _payments.IssueCatalogInvoiceAsync(category, inquiry.Reference ?? reference, inquiry.Amount.Value, inquiry.Currency, citizenUserId, cancellationToken);
        return RedirectToAction(nameof(Checkout), new { id = payment.PaymentId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Issue(Guid serviceId, CancellationToken cancellationToken)
    {
        var citizenUserId = UserId();
        if (citizenUserId is null) return Challenge();
        try
        {
            var payment = await _payments.IssueServiceInvoiceAsync(serviceId, citizenUserId, cancellationToken);
            return RedirectToAction(nameof(Checkout), new { id = payment.PaymentId });
        }
        catch (InvalidOperationException exception)
        {
            TempData["PaymentError"] = exception.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpGet]
    public async Task<IActionResult> Checkout(Guid id, CancellationToken cancellationToken)
    {
        var citizenUserId = UserId();
        if (citizenUserId is null) return Challenge();
        var payment = await _payments.GetOwnedAsync(id, citizenUserId, cancellationToken);
        return payment is null ? NotFound() : View(payment);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Checkout(Guid id, string sandboxAction, CancellationToken cancellationToken)
    {
        var citizenUserId = UserId();
        if (citizenUserId is null) return Challenge();
        try
        {
            var payment = await _payments.ApplySandboxActionAsync(id, citizenUserId, sandboxAction, cancellationToken);
            return RedirectToAction(nameof(Receipt), new { id = payment.PaymentId });
        }
        catch (InvalidOperationException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            var payment = await _payments.GetOwnedAsync(id, citizenUserId, cancellationToken);
            return payment is null ? NotFound() : View(payment);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Receipt(Guid id, CancellationToken cancellationToken)
    {
        var citizenUserId = UserId();
        if (citizenUserId is null) return Challenge();
        var payment = await _payments.GetOwnedAsync(id, citizenUserId, cancellationToken);
        return payment is null ? NotFound() : View(payment);
    }

    [HttpGet]
    public async Task<IActionResult> Pay(Guid id, CancellationToken cancellationToken)
    {
        var citizenUserId = UserId();
        if (citizenUserId is null) return Challenge();
        var existing = await _payments.GetForReportAsync(id, citizenUserId, cancellationToken);
        ViewBag.ReportId = id;
        ViewBag.Fee = _payments.FixedFeeUsd;
        ViewBag.AlreadyPaid = existing?.Status == "Paid";
        ViewBag.Reference = existing?.ProviderReference;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Pay(Guid id, string confirm, CancellationToken cancellationToken)
    {
        if (!string.Equals(confirm, "SANDBOX", StringComparison.Ordinal))
        {
            ModelState.AddModelError(string.Empty, "Type SANDBOX to confirm this test payment. Card details are not accepted.");
            ViewBag.ReportId = id;
            ViewBag.Fee = _payments.FixedFeeUsd;
            return View();
        }

        var citizenUserId = UserId();
        if (citizenUserId is null) return Challenge();
        try
        {
            var payment = await _payments.CompleteSandboxPaymentAsync(id, citizenUserId, cancellationToken);
            return RedirectToAction(nameof(Receipt), new { id = payment.PaymentId });
        }
        catch (InvalidOperationException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            ViewBag.ReportId = id;
            ViewBag.Fee = _payments.FixedFeeUsd;
            return View();
        }
    }

    private string? UserId() => User.FindFirstValue(ClaimTypes.NameIdentifier);
}