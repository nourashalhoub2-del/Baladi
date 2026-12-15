using Baladi.MunicipalityDesk.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace Baladi.MunicipalityDesk.Services;

public sealed class StaffRealtimeNotifier : IStaffRealtimeNotifier
{
    private readonly IHubContext<StaffCasesHub> _hub;

    public StaffRealtimeNotifier(IHubContext<StaffCasesHub> hub) => _hub = hub;

    public Task NotifyNewCaseAsync(Guid reportId, string caseNumber, string category, string department,
        CancellationToken cancellationToken = default)
    {
        return _hub.Clients.Group(StaffCasesHub.StaffGroup).SendAsync("newCase", new
        {
            reportId,
            caseNumber,
            category,
            department
        }, cancellationToken);
    }

    public Task NotifyCaseUpdatedAsync(Guid reportId, string caseNumber, string status,
        CancellationToken cancellationToken = default)
    {
        return _hub.Clients.Group(StaffCasesHub.StaffGroup).SendAsync("caseUpdated", new
        {
            reportId,
            caseNumber,
            status
        }, cancellationToken);
    }

    public Task NotifyDashboardRefreshAsync(CancellationToken cancellationToken = default)
    {
        return _hub.Clients.Group(StaffCasesHub.StaffGroup).SendAsync("dashboardRefresh", cancellationToken);
    }

    public Task NotifyAppointmentChangedAsync(Guid appointmentId, string status, CancellationToken cancellationToken = default)
    {
        return _hub.Clients.Group(StaffCasesHub.StaffGroup)
            .SendAsync("appointmentChanged", new { appointmentId, status }, cancellationToken);
    }
}