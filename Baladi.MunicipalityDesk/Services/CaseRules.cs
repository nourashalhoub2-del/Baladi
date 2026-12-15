using Baladi.SharedContracts.Enums;
namespace Baladi.MunicipalityDesk.Services;
public static class CaseRules
{
    public static bool IsTerminal(ReportStatus status) => status is ReportStatus.Resolved or ReportStatus.Closed
        or ReportStatus.Cancelled or ReportStatus.Rejected;
    public static int SlaHours(CasePriority priority, int normalHours) => priority switch
    {
        CasePriority.Low => checked(normalHours * 2),
        CasePriority.Normal => normalHours,
        CasePriority.High => Math.Min(normalHours, 24),
        CasePriority.Urgent => Math.Min(normalHours, 4),
        _ => throw new System.ComponentModel.DataAnnotations.ValidationException("Invalid priority.")
    };
    public static string SlaState(ReportStatus status, DateTimeOffset? due, DateTimeOffset? resolved,
        DateTimeOffset now) => status is ReportStatus.Cancelled or ReportStatus.Rejected ? "Not applicable"
        : due is null ? "Not set"
        : resolved.HasValue ? (resolved <= due ? "Met" : "Resolved late")
        : status is ReportStatus.Resolved or ReportStatus.Closed ? "Completion time unavailable"
        : now > due ? "Overdue" : "Within deadline";
}
