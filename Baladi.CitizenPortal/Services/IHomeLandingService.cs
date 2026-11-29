using Baladi.CitizenPortal.ViewModels;

namespace Baladi.CitizenPortal.Services;

public interface IHomeLandingService
{
    Task<HomeLandingViewModel> GetLandingStatsAsync(CancellationToken cancellationToken = default);
}