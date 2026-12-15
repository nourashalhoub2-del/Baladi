using Baladi.SharedContracts.Enums;

namespace Baladi.CitizenPortal.Services;

public static class ReportCitizenRules
{
    public static bool CanEdit(ReportStatus status) => status == ReportStatus.Submitted;

    public static bool CanCancel(ReportStatus status) => status == ReportStatus.Submitted;
}