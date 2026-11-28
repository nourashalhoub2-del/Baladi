using Baladi.MunicipalityDesk.Security;
using Baladi.MunicipalityDesk.Services;
using Baladi.MunicipalityDesk.ViewModels;
using Baladi.SharedContracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Baladi.MunicipalityDesk.Controllers;

[Authorize(Roles = RoleNames.StaffAreaRoles)]
public sealed class DashboardController : Controller
{
    private readonly IDashboardService _dashboard;
    private readonly CaseExportService _export;

    public DashboardController(IDashboardService dashboard, CaseExportService export)
    {
        _dashboard = dashboard;
        _export = export;
    }

    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] DashboardFilterViewModel filter, CancellationToken cancellationToken)
    {
        ViewBag.Departments = DepartmentCatalog.Departments;
        ViewBag.Categories = ComplaintCategoryCatalog.Categories;
        return View(await _dashboard.GetDashboardAsync(filter, cancellationToken));
    }

    [HttpGet]
    public async Task<IActionResult> ExportExcel([FromQuery] DashboardFilterViewModel filter, CancellationToken cancellationToken)
    {
        var bytes = await _export.ExportExcelAsync(filter, cancellationToken);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"baladi-cases-{DateTime.UtcNow:yyyyMMdd-HHmm}.xlsx");
    }

    [HttpGet]
    public async Task<IActionResult> ExportPdf([FromQuery] DashboardFilterViewModel filter, CancellationToken cancellationToken)
    {
        var bytes = await _export.ExportPdfAsync(filter, cancellationToken);
        return File(bytes, "application/pdf", $"baladi-cases-{DateTime.UtcNow:yyyyMMdd-HHmm}.pdf");
    }
}