using Baladi.SharedContracts.Enums;

namespace Baladi.CitizenPortal.Services;

public interface ICitizenRealtimeNotifier
{
    Task NotifyReportStatusChangedAsync(string? citizenUserId, Guid reportId, string caseNumber, ReportStatus status,
        long version, CancellationToken cancellationToken = default);

    Task NotifyAppointmentChangedAsync(string? citizenUserId, Guid appointmentId, string status,
        CancellationToken cancellationToken = default);
}