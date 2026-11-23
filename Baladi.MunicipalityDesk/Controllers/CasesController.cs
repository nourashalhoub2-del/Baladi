using Baladi.MunicipalityDesk.Security;
using Baladi.MunicipalityDesk.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Baladi.MunicipalityDesk.ViewModels;
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;

namespace Baladi.MunicipalityDesk.Controllers;

[Authorize(Roles = RoleNames.StaffAreaRoles)]
public class CasesController : Controller
{
    private readonly ICaseService _caseService;
    private readonly ILogger<CasesController> _logger;

    public CasesController(ICaseService caseService, ILogger<CasesController> logger)
    {
        _caseService = caseService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        return View(await _caseService.GetAllAsync(cancellationToken));
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        var municipalCase = await _caseService.GetByReportIdAsync(id, cancellationToken);
        if (municipalCase is null)
        {
            return NotFound();
        }

        return View(municipalCase);
    }

    [HttpGet]
    public async Task<IActionResult> UpdateStatus([FromRoute] Guid id, CancellationToken cancellationToken)
    {
        var model = new UpdateCaseStatusViewModel();
        if (!await LoadCaseAsync(id, model, cancellationToken))
        {
            return NotFound();
        }
        model.ExpectedVersion = model.Case!.Version;
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus([FromRoute] Guid id, UpdateCaseStatusViewModel model,
        CancellationToken cancellationToken)
    {
        if (!await LoadCaseAsync(id, model, cancellationToken))
        {
            return NotFound();
        }
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        try
        {
            var result = await _caseService.UpdateStatusAsync(id, model.NewStatus!.Value,
                model.ExpectedVersion!.Value, cancellationToken);
            TempData["SuccessMessage"] =
                "The municipality status was saved. Citizen synchronization is pending and will retry automatically.";
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (ValidationException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            if (!await LoadCaseAsync(id, model, cancellationToken))
            {
                return NotFound();
            }
            // The employee must review current data before making a new attempt.
            ModelState.Remove(nameof(model.ExpectedVersion));
            ModelState.Remove(nameof(model.NewStatus));
            model.ExpectedVersion = model.Case!.Version;
            model.NewStatus = null;
        }
        catch (Exception exception) when (exception is DbUpdateException or SqlException)
        {
            _logger.LogError(exception, "Could not save status for report {ReportId}; no event published.", id);
            ModelState.AddModelError(string.Empty, "The status could not be saved. Please reload the case before trying again.");
        }
        return View(model);
    }

    private async Task<bool> LoadCaseAsync(Guid id, UpdateCaseStatusViewModel model,
        CancellationToken cancellationToken)
    {
        model.ReportId = id;
        model.Case = await _caseService.GetByReportIdAsync(id, cancellationToken);
        if (model.Case is null)
        {
            return false;
        }
        model.AllowedStatuses = _caseService.GetAllowedNextStatuses(model.Case.Status);
        return true;
    }
}
