using Baladi.SharedContracts.Enums;

namespace Baladi.CitizenPortal.Services;

public interface ICitizenRealtimeNotifier
{
    Task NotifyReportStatusChangedAsync(string? citizenUserId, Guid reportId, string caseNumber, ReportStatus status,
        long version, CancellationToken cancellationToken = default);
}