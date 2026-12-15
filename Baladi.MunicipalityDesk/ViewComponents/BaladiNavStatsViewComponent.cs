using Baladi.MunicipalityDesk.Data;
using Baladi.SharedContracts.Enums;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baladi.MunicipalityDesk.ViewComponents;

public sealed class BaladiNavStatsViewComponent : ViewComponent
{
    private readonly MunicipalityDbContext _context;

    public BaladiNavStatsViewComponent(MunicipalityDbContext context) => _context = context;

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var openComplaints = await _context.Cases.AsNoTracking()
            .CountAsync(item => item.Status == ReportStatus.Submitted
                || item.Status == ReportStatus.UnderReview
                || item.Status == ReportStatus.Assigned
                || item.Status == ReportStatus.InProgress);
        return View(openComplaints);
    }
}