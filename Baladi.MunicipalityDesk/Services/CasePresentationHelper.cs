using Baladi.MunicipalityDesk.Models;
using Baladi.SharedContracts.Enums;

namespace Baladi.MunicipalityDesk.Services;

public static class CasePresentationHelper
{
    public static string PriorityLabel(MunicipalCase item) => item.Status switch
    {
        ReportStatus.Resolved or ReportStatus.Closed or ReportStatus.Cancelled or ReportStatus.Rejected => "Low",
        _ when (DateTimeOffset.UtcNow - item.CreatedAtUtc).TotalHours > 72
            && item.Status is ReportStatus.Submitted or ReportStatus.UnderReview => "High",
        ReportStatus.Submitted or ReportStatus.UnderReview => "Medium",
        _ => "Medium"
    };

    public static string PriorityCss(string priority) => priority switch
    {
        "High" => "baladi-priority-high",
        "Medium" => "baladi-priority-medium",
        _ => "baladi-priority-low"
    };

    public static bool IsUrgent(MunicipalCase item) =>
        PriorityLabel(item) == "High";
}