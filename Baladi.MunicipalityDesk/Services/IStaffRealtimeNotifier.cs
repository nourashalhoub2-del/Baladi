namespace Baladi.MunicipalityDesk.Services;

public interface IStaffRealtimeNotifier
{
    Task NotifyNewCaseAsync(Guid reportId, string caseNumber, string category, string department,
        CancellationToken cancellationToken = default);
    Task NotifyCaseUpdatedAsync(Guid reportId, string caseNumber, string status, CancellationToken cancellationToken = default);
    Task NotifyDashboardRefreshAsync(CancellationToken cancellationToken = default);
    Task NotifyAppointmentChangedAsync(Guid appointmentId, string status, CancellationToken cancellationToken = default);
}