using Baladi.CitizenPortal.Models;
using Baladi.CitizenPortal.ViewModels;

namespace Baladi.CitizenPortal.Services;

public interface IReportService
{
    Task<CreateReportResult> CreateAsync(CreateReportViewModel model, CancellationToken cancellationToken = default);
    Task<List<Report>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<Report?> GetByReportIdAsync(Guid reportId, CancellationToken cancellationToken = default);
}
