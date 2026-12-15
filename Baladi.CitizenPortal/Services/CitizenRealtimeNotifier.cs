using Baladi.CitizenPortal.Hubs;
using Baladi.SharedContracts.Enums;
using Microsoft.AspNetCore.SignalR;

namespace Baladi.CitizenPortal.Services;

public sealed class CitizenRealtimeNotifier : ICitizenRealtimeNotifier
{
    private readonly IHubContext<ReportUpdatesHub> _hub;

    public CitizenRealtimeNotifier(IHubContext<ReportUpdatesHub> hub) => _hub = hub;

    public Task NotifyReportStatusChangedAsync(string? citizenUserId, Guid reportId, string caseNumber,
        ReportStatus status, long version, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(citizenUserId))
        {
            return Task.CompletedTask;
        }

        return _hub.Clients.Group(ReportUpdatesHub.CitizenGroup(citizenUserId))
            .SendAsync("reportStatusChanged", new
            {
                reportId,
                caseNumber,
                status = status.ToString(),
                version
            }, cancellationToken);
    }

    public Task NotifyAppointmentChangedAsync(string? citizenUserId, Guid appointmentId, string status,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(citizenUserId))
        {
            return Task.CompletedTask;
        }

        return _hub.Clients.Group(ReportUpdatesHub.CitizenGroup(citizenUserId))
            .SendAsync("appointmentChanged", new { appointmentId, status }, cancellationToken);
    }
}