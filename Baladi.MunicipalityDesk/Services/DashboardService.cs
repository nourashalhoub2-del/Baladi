using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.ViewModels;
using Baladi.SharedContracts.Enums;
using Microsoft.EntityFrameworkCore;

namespace Baladi.MunicipalityDesk.Services;

public sealed class DashboardService : IDashboardService
{
    private readonly MunicipalityDbContext _context;

    public DashboardService(MunicipalityDbContext context) => _context = context;

    public async Task<DashboardViewModel> GetDashboardAsync(DashboardFilterViewModel filter,
        CancellationToken cancellationToken = default)
    {
        var from = filter.FromUtc?.ToUniversalTime();
        var to = filter.ToUtc?.ToUniversalTime().AddDays(1).AddTicks(-1);

        var query = _context.Cases.AsNoTracking();
        if (from.HasValue)
        {
            query = query.Where(item => item.CreatedAtUtc >= from);
        }

        if (to.HasValue)
        {
            query = query.Where(item => item.CreatedAtUtc <= to);
        }

        if (!string.IsNullOrWhiteSpace(filter.Department))
        {
            query = query.Where(item => item.Department == filter.Department);
        }

        if (!string.IsNullOrWhiteSpace(filter.Category))
        {
            query = query.Where(item => item.Category == filter.Category);
        }

        var cases = await query.ToListAsync(cancellationToken);

        var resolved = cases.Where(item =>
            item.Status is ReportStatus.Resolved or ReportStatus.Closed && item.UpdatedAtUtc.HasValue).ToList();
        double? averageHours = resolved.Count == 0
            ? null
            : resolved.Average(item => (item.UpdatedAtUtc!.Value - item.CreatedAtUtc).TotalHours);

        return new DashboardViewModel
        {
            Filter = filter,
            TotalCases = cases.Count,
            SubmittedCount = cases.Count(item => item.Status == ReportStatus.Submitted),
            PendingReviewCount = cases.Count(item => item.Status == ReportStatus.UnderReview),
            InProgressCount = cases.Count(item => item.Status is ReportStatus.Assigned or ReportStatus.InProgress),
            ResolvedCount = cases.Count(item => item.Status is ReportStatus.Resolved or ReportStatus.Closed),
            RejectedCount = cases.Count(item => item.Status == ReportStatus.Rejected),
            CancelledCount = cases.Count(item => item.Status == ReportStatus.Cancelled),
            AverageResolutionHours = averageHours,
            StatusChart = cases.GroupBy(item => item.Status)
                .Select(group => new ChartSliceViewModel { Label = group.Key.ToString(), Value = group.Count() })
                .OrderByDescending(item => item.Value).ToList(),
            CategoryChart = cases.GroupBy(item => item.Category)
                .Select(group => new ChartSliceViewModel { Label = group.Key, Value = group.Count() })
                .OrderByDescending(item => item.Value).Take(8).ToList(),
            DepartmentChart = cases.GroupBy(item => item.Department)
                .Select(group => new ChartSliceViewModel { Label = group.Key, Value = group.Count() })
                .OrderByDescending(item => item.Value).ToList(),
            MonthlyTrend = cases
                .GroupBy(item => item.CreatedAtUtc.ToString("yyyy-MM"))
                .OrderBy(group => group.Key)
                .Select(group => new MonthlyTrendViewModel
                {
                    Month = group.Key,
                    Created = group.Count(),
                    Resolved = group.Count(item => item.Status is ReportStatus.Resolved or ReportStatus.Closed)
                }).ToList()
        };
    }
}