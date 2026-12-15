using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Security;
using Baladi.MunicipalityDesk.ViewModels;
using Baladi.SharedContracts.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baladi.MunicipalityDesk.Controllers;

[Authorize(Roles = RoleNames.StaffAreaRoles)]
public sealed class DepartmentsController : Controller
{
    private readonly MunicipalityDbContext _context;

    public DepartmentsController(MunicipalityDbContext context) => _context = context;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var cases = await _context.Cases.AsNoTracking().ToListAsync(cancellationToken);
        var model = cases
            .GroupBy(item => item.Department)
            .Select(group => new DepartmentSummaryViewModel
            {
                Name = group.Key,
                OpenCases = group.Count(item => item.Status is not (ReportStatus.Resolved or ReportStatus.Closed
                    or ReportStatus.Rejected or ReportStatus.Cancelled)),
                TotalCases = group.Count()
            })
            .OrderByDescending(item => item.TotalCases)
            .ToList();
        return View(model);
    }
}