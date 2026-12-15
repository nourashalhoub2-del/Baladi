using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.ViewModels;
using Baladi.SharedContracts.Enums;
using Microsoft.EntityFrameworkCore;
using static Baladi.MunicipalityDesk.Services.CasePresentationHelper;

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

        var payments = await _context.Payments.AsNoTracking().ToListAsync(cancellationToken);
        var taxReceipts = await (from receipt in _context.TaxPayments.AsNoTracking()
            join charge in _context.TaxCharges on receipt.ChargeId equals charge.Id
            where receipt.Outcome == Baladi.SharedContracts.Finance.PaymentOutcome.Accepted
            select new Models.MunicipalPayment
            {
                PaymentId = receipt.Id, Amount = charge.Amount, Currency = charge.Currency,
                Category = "municipal-tax", Status = "Paid"
            }).ToListAsync(cancellationToken);
        payments.AddRange(taxReceipts);
        var paid = payments.Where(item => item.Status == "Paid").ToList();
        var revenue = paid.GroupBy(item => new { item.Category, item.Currency })
            .Select(group => new RevenueSliceViewModel
            {
                Category = string.IsNullOrWhiteSpace(group.Key.Category) ? "municipal-fee" : group.Key.Category,
                Currency = group.Key.Currency,
                Amount = group.Sum(item => item.Amount),
                Count = group.Count()
            }).ToList();
        var todayDate = DateOnly.FromDateTime(Baladi.SharedContracts.LebanonTime.ToLocal(DateTimeOffset.UtcNow));
        var office = await _context.Offices.AsNoTracking().FirstOrDefaultAsync(item => item.IsActive, cancellationToken);
        var slotTotal = 0;
        var slotOpen = 0;
        if (office is not null)
        {
            var hour = await _context.OfficeHours.AsNoTracking().FirstOrDefaultAsync(item => item.OfficeId == office.OfficeId && item.DayOfWeek == (int)todayDate.DayOfWeek, cancellationToken);
            var closure = await _context.OfficeClosures.AsNoTracking().FirstOrDefaultAsync(item => item.OfficeId == office.OfficeId && item.Date == todayDate, cancellationToken);
            var dayStart = Baladi.SharedContracts.LebanonTime.ToUtc(todayDate, TimeOnly.MinValue);
            var taken = await _context.Appointments.AsNoTracking()
                .Where(item => item.OfficeId == office.OfficeId && item.StartsAtUtc >= dayStart && item.StartsAtUtc < dayStart.AddDays(1)
                    && (item.Status == "Requested" || item.Status == "Confirmed"))
                .GroupBy(item => item.StartsAtUtc)
                .Select(group => new { group.Key, Count = group.Count() })
                .ToListAsync(cancellationToken);
            var slots = Baladi.SharedContracts.AppointmentCalendar.Describe(todayDate, hour is null ? null : new Baladi.SharedContracts.Messages.OfficeHourPayload
            {
                OfficeId = hour.OfficeId, DayOfWeek = hour.DayOfWeek, IsClosed = hour.IsClosed, Opens = hour.Opens, Closes = hour.Closes,
                BreakStarts = hour.BreakStarts, BreakEnds = hour.BreakEnds, SlotMinutes = hour.SlotMinutes, Capacity = hour.Capacity
            }, closure?.Reason, taken.ToDictionary(item => item.Key, item => item.Count));
            slotTotal = slots.Count(item => item.Status is Baladi.SharedContracts.AppointmentCalendar.Available or Baladi.SharedContracts.AppointmentCalendar.Booked or Baladi.SharedContracts.AppointmentCalendar.FullyBooked or Baladi.SharedContracts.AppointmentCalendar.Past);
            slotOpen = slots.Count(item => item.Status == Baladi.SharedContracts.AppointmentCalendar.Available);
        }

        var resolvedCount = cases.Count(item => item.Status is ReportStatus.Resolved or ReportStatus.Closed);
        var pendingCount = cases.Count - resolvedCount - cases.Count(item =>
            item.Status is ReportStatus.Rejected or ReportStatus.Cancelled);
        var resolutionPercent = cases.Count == 0 ? 0 : Math.Round(100d * resolvedCount / cases.Count, 1);

        return new DashboardViewModel
        {
            Filter = filter,
            TotalCases = cases.Count,
            SubmittedCount = cases.Count(item => item.Status == ReportStatus.Submitted),
            PendingReviewCount = cases.Count(item => item.Status == ReportStatus.UnderReview),
            InProgressCount = cases.Count(item => item.Status is ReportStatus.Assigned or ReportStatus.InProgress),
            ResolvedCount = resolvedCount,
            RejectedCount = cases.Count(item => item.Status == ReportStatus.Rejected),
            CancelledCount = cases.Count(item => item.Status == ReportStatus.Cancelled),
            UrgentCount = cases.Count(IsUrgent),
            PendingCount = pendingCount,
            ResolutionPercent = resolutionPercent,
            AverageResolutionHours = averageHours,
            RecentCases = cases
                .OrderByDescending(item => item.CreatedAtUtc)
                .Take(12)
                .Select(item => new RecentCaseRowViewModel
                {
                    ReportId = item.ReportId,
                    CaseNumber = item.CaseNumber,
                    Category = item.Category,
                    Location = item.Location,
                    Priority = PriorityLabel(item),
                    Status = item.Status,
                    Department = item.Department,
                    CreatedAtUtc = item.CreatedAtUtc
                }).ToList(),
            StatusChart = cases.GroupBy(item => item.Status)
                .Select(group => new ChartSliceViewModel { Label = group.Key.ToString(), Value = group.Count() })
                .OrderByDescending(item => item.Value).ToList(),
            CategoryChart = cases.GroupBy(item => item.Category)
                .Select(group => new ChartSliceViewModel { Label = group.Key, Value = group.Count() })
                .OrderByDescending(item => item.Value).Take(8).ToList(),
            DepartmentChart = cases.GroupBy(item => item.Department)
                .Select(group => new ChartSliceViewModel { Label = group.Key, Value = group.Count() })
                .OrderByDescending(item => item.Value).ToList(),
            // Location breakdown uses free-text location data (not invented regions).
            LocationChart = cases
                .GroupBy(item => string.IsNullOrWhiteSpace(item.Location) ? "Unknown" : item.Location.Trim())
                .Select(group => new ChartSliceViewModel { Label = group.Key.Length > 36 ? group.Key[..36] + "…" : group.Key, Value = group.Count() })
                .OrderByDescending(item => item.Value).Take(6).ToList(),
            MonthlyTrend = cases
                .GroupBy(item => item.CreatedAtUtc.ToString("yyyy-MM"))
                .OrderBy(group => group.Key)
                .Select(group => new MonthlyTrendViewModel
                {
                    Month = group.Key,
                    Created = group.Count(),
                    Resolved = group.Count(item => item.Status is ReportStatus.Resolved or ReportStatus.Closed)
                }).ToList(),
            TodayAppointments = await contextAppointments(cancellationToken),
            UpcomingAppointments = await _context.Appointments.CountAsync(item => item.StartsAtUtc >= DateTimeOffset.UtcNow && item.Status == "Confirmed", cancellationToken),
            OutstandingPayments = await _context.Payments.CountAsync(item => item.Status == "Issued", cancellationToken),
            PendingApplications = await _context.Applications.CountAsync(item => item.Status == "Submitted" || item.Status == "UnderReview", cancellationToken),
            PublishedAnnouncements = await _context.MunicipalAnnouncements.CountAsync(item => item.IsPublished, cancellationToken),
            ActiveServices = await _context.MunicipalServices.CountAsync(item => item.IsActive, cancellationToken),
            SuccessfulPayments = paid.Count,
            FailedPayments = payments.Count(item => item.Status == "Declined"),
            CancelledPayments = payments.Count(item => item.Status == "Cancelled"),
            AppointmentSlotsToday = slotTotal,
            AppointmentSlotsAvailable = slotOpen,
            RevenueByCategory = revenue
        };

        async Task<int> contextAppointments(CancellationToken token)
        {
            var local = Baladi.SharedContracts.LebanonTime.ToLocal(DateTimeOffset.UtcNow).Date;
            var start = Baladi.SharedContracts.LebanonTime.ToUtc(DateOnly.FromDateTime(local), TimeOnly.MinValue);
            var end = start.AddDays(1);
            return await _context.Appointments.CountAsync(item => item.StartsAtUtc >= start && item.StartsAtUtc < end && item.Status == "Confirmed", token);
        }
    }
}
