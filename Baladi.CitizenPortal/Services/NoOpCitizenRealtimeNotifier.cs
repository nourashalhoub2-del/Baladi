using Baladi.SharedContracts.Enums;

namespace Baladi.CitizenPortal.Services;

public sealed class NoOpCitizenRealtimeNotifier : ICitizenRealtimeNotifier
{
    public Task NotifyReportStatusChangedAsync(string? citizenUserId, Guid reportId, string caseNumber,
        ReportStatus status, long version, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task NotifyAppointmentChangedAsync(string? citizenUserId, Guid appointmentId, string status,
        CancellationToken cancellationToken = default) => Task.CompletedTask;
}