using Baladi.MunicipalityDesk.Models;

namespace Baladi.MunicipalityDesk.Repositories;

public interface ICaseHistoryRepository
{
    Task<List<CaseHistoryEntry>> GetForReportAsync(Guid reportId, CancellationToken cancellationToken = default);
    Task AddAsync(CaseHistoryEntry entry, CancellationToken cancellationToken = default);
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}