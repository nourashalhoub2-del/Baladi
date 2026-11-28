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

    public double? AverageResolutionHours { get; init; }

    public IReadOnlyList<ChartSliceViewModel> StatusChart { get; init; } = [];
    public IReadOnlyList<ChartSliceViewModel> CategoryChart { get; init; } = [];
    public IReadOnlyList<ChartSliceViewModel> DepartmentChart { get; init; } = [];
    public IReadOnlyList<MonthlyTrendViewModel> MonthlyTrend { get; init; } = [];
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