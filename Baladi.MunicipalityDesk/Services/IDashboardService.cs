using Baladi.MunicipalityDesk.ViewModels;

namespace Baladi.MunicipalityDesk.Services;

public interface IDashboardService
{
    Task<DashboardViewModel> GetDashboardAsync(DashboardFilterViewModel filter,
        CancellationToken cancellationToken = default);
}