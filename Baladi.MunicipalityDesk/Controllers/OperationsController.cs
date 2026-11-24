using System.ComponentModel.DataAnnotations;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Services;
using Baladi.MunicipalityDesk.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
namespace Baladi.MunicipalityDesk.Controllers;

[Authorize(Roles = "Admin,Manager")]
public sealed class OperationsController(OperationsCatalogService catalog) : Controller
{
    public async Task<IActionResult> Index(CancellationToken token) => View(await catalog.ListAsync(token));
    [HttpGet]
    public async Task<IActionResult> Department(Guid? id, CancellationToken token)
    {
        var item = id is null ? new Department() : await catalog.DepartmentAsync(id.Value, token);
        return item is null ? NotFound() : View(item);
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Department(Department model, CancellationToken token)
    {
        if (ModelState.IsValid)
        {
            try { await catalog.SaveDepartmentAsync(model, token); return RedirectToAction(nameof(Index)); }
            catch (ValidationException ex) { ModelState.AddModelError("", ex.Message); }
            catch (DbUpdateException) { ModelState.AddModelError("", "Could not save; check for a duplicate name and retry."); }
        }
        return View(model);
    }
    [HttpGet]
    public async Task<IActionResult> Crew(Guid? id, CancellationToken token)
    {
        var item = id is null ? new Crew() : await catalog.CrewAsync(id.Value, token);
        if (item is null) return NotFound();
        var model = new EditCrewViewModel { Crew = item };
        await FillAsync(model, token); return View(model);
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Crew(EditCrewViewModel model, CancellationToken token)
    {
        if (ModelState.IsValid)
        {
            try { await catalog.SaveCrewAsync(model.Crew, token); return RedirectToAction(nameof(Index)); }
            catch (ValidationException ex) { ModelState.AddModelError("", ex.Message); }
            catch (DbUpdateException) { ModelState.AddModelError("", "Could not save; check for a duplicate name and retry."); }
        }
        await FillAsync(model, token); return View(model);
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteDepartment(Guid id, CancellationToken token)
    {
        try { await catalog.DeleteDepartmentAsync(id, token); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (ValidationException ex) { TempData["WarningMessage"] = ex.Message; }
        catch (DbUpdateException) { TempData["WarningMessage"] = "Department is in use; deactivate it instead."; }
        return RedirectToAction(nameof(Index));
    }
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteCrew(Guid id, CancellationToken token)
    {
        try { await catalog.DeleteCrewAsync(id, token); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (ValidationException ex) { TempData["WarningMessage"] = ex.Message; }
        catch (DbUpdateException) { TempData["WarningMessage"] = "Crew is in use; deactivate it instead."; }
        return RedirectToAction(nameof(Index));
    }
    private async Task FillAsync(EditCrewViewModel model, CancellationToken token)
    {
        var list = await catalog.ListAsync(token);
        model.Departments = list.Departments.Where(x => x.IsActive)
            .Select(x => new SelectListItem(x.Name, x.Id.ToString())).ToList();
    }
}
