using Baladi.MunicipalityDesk.ViewModels;
namespace Baladi.MunicipalityDesk.Services;
public interface ICaseManagementService
{
    Task<ManageCaseViewModel> LoadAsync(Guid id, CancellationToken token = default);
    Task FillOptionsAsync(ManageCaseViewModel model, CancellationToken token = default);
    Task UpdateAsync(Guid id, ManageCaseViewModel model, string actorId, string actorName, CancellationToken token = default);
}
