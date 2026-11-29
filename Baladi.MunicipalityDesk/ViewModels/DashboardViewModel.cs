namespace Baladi.MunicipalityDesk.ViewModels;

public sealed class DashboardViewModel
{
    public required DashboardFilterViewModel Filter { get; init; }

    public int TotalCases { get; init; }
    public int SubmittedCount { get; init; }
    public int PendingReviewCount { get; init; }
    public int InProgressCount { get; init; }
    public int ResolvedCount { get; init; }
    public int RejectedCount { get; init; }
    public int CancelledCount { get; init; }
    public int UrgentCount { get; init; }
    public int PendingCount { get; init; }
    public double ResolutionPercent { get; init; }

    public double? AverageResolutionHours { get; init; }

    public IReadOnlyList<RecentCaseRowViewModel> RecentCases { get; init; } = [];

    public IReadOnlyList<ChartSliceViewModel> StatusChart { get; init; } = [];
    public IReadOnlyList<ChartSliceViewModel> CategoryChart { get; init; } = [];
    public IReadOnlyList<ChartSliceViewModel> DepartmentChart { get; init; } = [];
    public IReadOnlyList<ChartSliceViewModel> LocationChart { get; init; } = [];
    public IReadOnlyList<MonthlyTrendViewModel> MonthlyTrend { get; init; } = [];
    public int TodayAppointments { get; init; }
    public int UpcomingAppointments { get; init; }
    public int OutstandingPayments { get; init; }
    public int PendingApplications { get; init; }
    public int PublishedAnnouncements { get; init; }
    public int ActiveServices { get; init; }
    public int SuccessfulPayments { get; init; }
    public int FailedPayments { get; init; }
    public int CancelledPayments { get; init; }
    public int AppointmentSlotsToday { get; init; }
    public int AppointmentSlotsAvailable { get; init; }
    public IReadOnlyList<RevenueSliceViewModel> RevenueByCategory { get; init; } = [];
}

public sealed class RevenueSliceViewModel
{
    public required string Category { get; init; }
    public required string Currency { get; init; }
    public decimal Amount { get; init; }
    public int Count { get; init; }
}

public sealed class ChartSliceViewModel
{
    public required string Label { get; init; }
    public int Value { get; init; }
}

public sealed class MonthlyTrendViewModel
{
    public required string Month { get; init; }
    public int Created { get; init; }
    public int Resolved { get; init; }
}