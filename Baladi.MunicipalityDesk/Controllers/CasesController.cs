using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Repositories;
using Baladi.MunicipalityDesk.Security;
using Baladi.MunicipalityDesk.Services;
using Baladi.MunicipalityDesk.ViewModels;
using Baladi.SharedContracts.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Baladi.MunicipalityDesk.Controllers;

[Authorize(Roles = RoleNames.StaffAreaRoles)]
public class CasesController : Controller
{
    private readonly ICaseManagementService _management;
    private readonly ICaseService _caseService;
    private readonly ICaseNoteService _noteService;
    private readonly ICaseHistoryRepository _historyRepository;
    private readonly UserManager<StaffUser> _userManager;
    private readonly ILogger<CasesController> _logger;

    public CasesController(
        ICaseService caseService,
        ICaseManagementService management,
        ICaseNoteService noteService,
        ICaseHistoryRepository historyRepository,
        UserManager<StaffUser> userManager,
        ILogger<CasesController> logger)
    {
        _management = management;
        _caseService = caseService;
        _noteService = noteService;
        _historyRepository = historyRepository;
        _userManager = userManager;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken, string? search = null,
        ReportStatus? status = null, CasePriority? priority = null, Guid? departmentId = null, bool overdueOnly = false, int page = 1)
    {
        IEnumerable<MunicipalCase> cases = await _caseService.GetAllAsync(cancellationToken);
        ViewBag.TotalComplaints = cases.Count();
        ViewBag.InProgress = cases.Count(x => x.Status is ReportStatus.Assigned or ReportStatus.InProgress);
        ViewBag.Resolved = cases.Count(x => x.Status is ReportStatus.Resolved or ReportStatus.Closed);
        if (!string.IsNullOrWhiteSpace(search)) cases = cases.Where(x => x.CaseNumber.Contains(search, StringComparison.OrdinalIgnoreCase)
            || x.Location.Contains(search, StringComparison.OrdinalIgnoreCase)
            || x.Category.Contains(search, StringComparison.OrdinalIgnoreCase)
            || x.Description.Contains(search, StringComparison.OrdinalIgnoreCase));
        if (status.HasValue) cases = cases.Where(x => x.Status == status);
        if (priority.HasValue) cases = cases.Where(x => x.Priority == priority);
        if (departmentId.HasValue) cases = cases.Where(x => x.DepartmentId == departmentId);
        if (overdueOnly) cases = cases.Where(x => CaseRules.SlaState(x.Status, x.SlaDueAtUtc, x.ResolvedAtUtc, DateTimeOffset.UtcNow) == "Overdue");
        var filters = new ManageCaseViewModel();
        await _management.FillOptionsAsync(filters, cancellationToken);
        ViewBag.Departments = filters.Departments;
        var filtered = cases.ToList();
        const int pageSize = 5;
        var pageCount = Math.Max(1, (int)Math.Ceiling(filtered.Count / (double)pageSize));
        page = Math.Clamp(page, 1, pageCount);
        ViewBag.FilteredCount = filtered.Count;
        ViewBag.Page = page;
        ViewBag.PageCount = pageCount;
        ViewBag.Search = search;
        ViewBag.Status = status;
        ViewBag.Priority = priority;
        ViewBag.DepartmentId = departmentId;
        ViewBag.OverdueOnly = overdueOnly;
        ViewBag.FirstItem = filtered.Count == 0 ? 0 : (page - 1) * pageSize + 1;
        ViewBag.LastItem = Math.Min(page * pageSize, filtered.Count);
        return View(filtered.Skip((page - 1) * pageSize).Take(pageSize).ToList());
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        var municipalCase = await _caseService.GetByReportIdAsync(id, cancellationToken);
        if (municipalCase is null)
        {
            return NotFound();
        }

        var model = new CaseDetailsViewModel
        {
            Case = municipalCase,
            Notes = await _noteService.GetForReportAsync(id, cancellationToken),
            History = await _historyRepository.GetForReportAsync(id, cancellationToken),
            NoteForm = new AddCaseNoteViewModel { ReportId = id }
        };
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddNote(Guid id, AddCaseNoteViewModel model, CancellationToken cancellationToken)
    {
        model.ReportId = id;
        var staffUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (staffUserId is null)
        {
            return Challenge();
        }

        var staff = await _userManager.GetUserAsync(User);
        if (staff is null)
        {
            return Challenge();
        }

        if (!ModelState.IsValid)
        {
            var municipalCase = await _caseService.GetByReportIdAsync(id, cancellationToken);
            if (municipalCase is null)
            {
                return NotFound();
            }

            return View(nameof(Details), new CaseDetailsViewModel
            {
                Case = municipalCase,
                Notes = await _noteService.GetForReportAsync(id, cancellationToken),
                History = await _historyRepository.GetForReportAsync(id, cancellationToken),
                NoteForm = model
            });
        }

        try
        {
            await _noteService.AddAsync(staffUserId, staff.FullName, model, cancellationToken);
            TempData["SuccessMessage"] = "Internal note added.";
        }
        catch (ValidationException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            var municipalCase = await _caseService.GetByReportIdAsync(id, cancellationToken);
            if (municipalCase is null)
            {
                return NotFound();
            }

            return View(nameof(Details), new CaseDetailsViewModel
            {
                Case = municipalCase,
                Notes = await _noteService.GetForReportAsync(id, cancellationToken),
                History = await _historyRepository.GetForReportAsync(id, cancellationToken),
                NoteForm = model
            });
        }

        return RedirectToAction(nameof(Details), new { id });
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

    [HttpGet]
    public async Task<IActionResult> Manage(Guid id, CancellationToken token)
    {
        try { return View(await _management.LoadAsync(id, token)); }
        catch (KeyNotFoundException) { return NotFound(); }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Manage(Guid id, ManageCaseViewModel model, CancellationToken token)
    {
        model.ReportId = id;
        var staff = await _userManager.GetUserAsync(User);
        if (staff is null) return Challenge();
        if (ModelState.IsValid)
        {
            try
            {
                await _management.UpdateAsync(id, model, staff.Id, staff.FullName, token);
                TempData["SuccessMessage"] = "Case management saved. The citizen will receive the confirmed update.";
                return RedirectToAction(nameof(Details), new { id });
            }
            catch (KeyNotFoundException) { return NotFound(); }
            catch (ValidationException ex) { ModelState.AddModelError("", ex.Message); }
            catch (DbUpdateConcurrencyException)
            { ModelState.AddModelError("", "Another user changed this case. Reload this page and review the latest information before saving."); }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Could not save case management {ReportId}", id);
                ModelState.AddModelError("", "Could not save. Reload the case and check that the selected assignments still exist.");
            }
        }
        try { await _management.FillOptionsAsync(model, token); }
        catch (KeyNotFoundException) { return NotFound(); }
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Photo(Guid id, CancellationToken token)
    {
        var item = await _caseService.GetByReportIdAsync(id, token);
        if (item?.PhotoContent is null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers.CacheControl = "no-store";
        return File(item.PhotoContent, Baladi.SharedContracts.ReportPhoto.Validate(item.PhotoContent)!);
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
