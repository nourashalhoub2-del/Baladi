using Baladi.CitizenPortal.Models;
using Baladi.CitizenPortal.ViewModels;

namespace Baladi.CitizenPortal.Services;

public interface IReportService
{
    Task<CreateReportResult> CreateAsync(string citizenUserId, CreateReportViewModel model,
        CancellationToken cancellationToken = default);
    Task<List<Report>> GetAllForCitizenAsync(string citizenUserId, CancellationToken cancellationToken = default);
    Task<Report?> GetByReportIdForCitizenAsync(Guid reportId, string citizenUserId,
        CancellationToken cancellationToken = default);
}
