using Baladi.CitizenPortal.Models;

namespace Baladi.CitizenPortal.ViewModels;

public sealed class CitizenReportsIndexViewModel
{
    public IReadOnlyList<Report> Reports { get; init; } = [];
    public int TotalCount { get; init; }
    public int PendingCount { get; init; }
    public int UnderReviewCount { get; init; }
    public int ResolvedCount { get; init; }
}