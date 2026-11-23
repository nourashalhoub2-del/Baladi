using System.Security.Claims;
using Baladi.CitizenPortal.Services;
using Baladi.CitizenPortal.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection;
using System.ComponentModel.DataAnnotations;

namespace Baladi.CitizenPortal.Controllers;

[Authorize]
public class ReportsController : Controller
{
    private readonly IReportService _reportService;
    private readonly ILogger<ReportsController> _logger;
    private readonly IDataProtector _submissionProtector;

    public ReportsController(IReportService reportService, ILogger<ReportsController> logger,
        IDataProtectionProvider protectionProvider)
    {
        _reportService = reportService;
        _logger = logger;
        _submissionProtector = protectionProvider.CreateProtector("Baladi.ReportSubmission.v1");
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var citizenUserId = RequireCitizenUserId();
        if (citizenUserId is null)
        {
            return Challenge();
        }

        return View(await _reportService.GetAllForCitizenAsync(citizenUserId, cancellationToken));
    }

    [HttpGet]
    public IActionResult Create()
    {
        return View(new CreateReportViewModel
        {
            SubmissionToken = _submissionProtector.Protect(Guid.NewGuid().ToString())
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        CreateReportViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        try
        {
            var citizenUserId = RequireCitizenUserId();
            if (citizenUserId is null)
            {
                return Challenge();
            }

            var result = await _reportService.CreateAsync(citizenUserId, model, cancellationToken);
            if (result.IsReplay)
            {
                TempData["WarningMessage"] =
                    $"This form was already saved as {result.Report.CaseNumber}. " +
                    "Your existing report is shown below; no new report or message was created.";
            }
            else
            {
                TempData["SuccessMessage"] =
                    $"Your report {result.Report.CaseNumber} was saved. Synchronization with the municipality is pending and will retry automatically.";
            }

            return RedirectToAction(nameof(Details), new { id = result.Report.ReportId });
        }
        catch (ValidationException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(model);
        }
        catch (DbUpdateException exception)
        {
            _logger.LogError(exception, "Could not save a citizen report.");
            ModelState.AddModelError(string.Empty,
                "Your report could not be saved. Please try again.");
            return View(model);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        var citizenUserId = RequireCitizenUserId();
        if (citizenUserId is null)
        {
            return Challenge();
        }

        var report = await _reportService.GetByReportIdForCitizenAsync(id, citizenUserId, cancellationToken);
        if (report is null)
        {
            _logger.LogWarning("Citizen {CitizenUserId} was denied access to report {ReportId}.", citizenUserId, id);
            return NotFound();
        }

        return View(report);
    }

    private string? RequireCitizenUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier);
    }
}
