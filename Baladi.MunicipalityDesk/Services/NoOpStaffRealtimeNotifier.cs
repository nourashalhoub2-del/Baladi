namespace Baladi.MunicipalityDesk.Services;

public sealed class NoOpStaffRealtimeNotifier : IStaffRealtimeNotifier
{
    public Task NotifyNewCaseAsync(Guid reportId, string caseNumber, string category, string department,
        CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task NotifyCaseUpdatedAsync(Guid reportId, string caseNumber, string status,
        CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task NotifyDashboardRefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task NotifyAppointmentChangedAsync(Guid appointmentId, string status, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}