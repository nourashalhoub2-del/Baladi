using Baladi.CitizenPortal.Models;
using Baladi.SharedContracts.Messages;

namespace Baladi.CitizenPortal.Repositories;

public interface IReportRepository
{
    Task<bool> TryApplyStatusAsync(CaseStatusChanged message, long expectedVersion,
        CancellationToken cancellationToken = default);
    Task<List<Report>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<Report?> GetByReportIdAsync(Guid reportId, CancellationToken cancellationToken = default);
    Task AddAsync(Report entity, CancellationToken cancellationToken = default);
    Task UpdateAsync(Report entity, CancellationToken cancellationToken = default);
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
