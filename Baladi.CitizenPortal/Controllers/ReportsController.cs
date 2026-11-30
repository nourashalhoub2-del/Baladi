using System.Security.Claims;
using Baladi.CitizenPortal.Services;
using Baladi.SharedContracts.Enums;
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

        var reports = await _reportService.GetAllForCitizenAsync(citizenUserId, cancellationToken);
        var model = new CitizenReportsIndexViewModel
        {
            Reports = reports,
            TotalCount = reports.Count,
            PendingCount = reports.Count(r => r.Status == ReportStatus.Submitted),
            UnderReviewCount = reports.Count(r => r.Status == ReportStatus.UnderReview
                                                    || r.Status == ReportStatus.Assigned
                                                    || r.Status == ReportStatus.InProgress),
            ResolvedCount = reports.Count(r => r.Status == ReportStatus.Resolved || r.Status == ReportStatus.Closed)
        };
        return View(model);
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
    [RequestSizeLimit(1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 1024 * 1024)]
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

        ViewBag.CanEdit = ReportCitizenRules.CanEdit(report.Status);
        ViewBag.CanCancel = ReportCitizenRules.CanCancel(report.Status);
        return View(report);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken)
    {
        var citizenUserId = RequireCitizenUserId();
        if (citizenUserId is null)
        {
            return Challenge();
        }

        var report = await _reportService.GetByReportIdForCitizenAsync(id, citizenUserId, cancellationToken);
        if (report is null)
        {
            return NotFound();
        }

        if (!ReportCitizenRules.CanEdit(report.Status))
        {
            TempData["WarningMessage"] = "This report can no longer be edited.";
            return RedirectToAction(nameof(Details), new { id });
        }

        return View(new EditReportViewModel
        {
            ReportId = report.ReportId,
            ExpectedVersion = report.Version,
            CaseNumber = report.CaseNumber,
            Category = report.Category,
            Description = report.Description,
            Location = report.Location
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(EditReportViewModel model, CancellationToken cancellationToken)
    {
        var citizenUserId = RequireCitizenUserId();
        if (citizenUserId is null)
        {
            return Challenge();
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        try
        {
            var result = await _reportService.UpdateAsync(citizenUserId, model, cancellationToken);
            TempData["SuccessMessage"] =
                $"Report {result.Report.CaseNumber} edit was requested. Confirmed details will appear after municipality synchronization. A request based on an older case version may be rejected.";
            return RedirectToAction(nameof(Details), new { id = result.Report.ReportId });
        }
        catch (ValidationException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(model);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(model);
        }
        catch (DbUpdateException exception)
        {
            _logger.LogError(exception, "Could not update report {ReportId}.", model.ReportId);
            ModelState.AddModelError(string.Empty, "Your report could not be saved. Please try again.");
            return View(model);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(Guid id, long expectedVersion, CancellationToken cancellationToken)
    {
        var citizenUserId = RequireCitizenUserId();
        if (citizenUserId is null)
        {
            return Challenge();
        }

        try
        {
            var result = await _reportService.CancelAsync(citizenUserId, id, expectedVersion, cancellationToken);
            TempData["SuccessMessage"] =
                $"Report {result.Report.CaseNumber} cancellation was requested. The status changes only after municipality confirmation; a request may be rejected if processing has started.";
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (ValidationException exception)
        {
            TempData["WarningMessage"] = exception.Message;
        }
        catch (DbUpdateConcurrencyException exception)
        {
            TempData["WarningMessage"] = exception.Message;
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> Photo(Guid id, CancellationToken cancellationToken)
    {
        var userId = RequireCitizenUserId();
        if (userId is null) return Challenge();
        var report = await _reportService.GetByReportIdForCitizenAsync(id, userId, cancellationToken);
        if (report?.PhotoContent is null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return File(report.PhotoContent, Baladi.SharedContracts.ReportPhoto.Validate(report.PhotoContent)!);
    }

    private string? RequireCitizenUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier);
    }
}
