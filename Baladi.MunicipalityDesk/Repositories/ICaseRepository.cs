using Baladi.MunicipalityDesk.Models;
using Baladi.SharedContracts.Enums;

namespace Baladi.MunicipalityDesk.Repositories;

public interface ICaseRepository
{
    // Executes immediately: compare the existing version and change only status fields atomically.
    Task<bool> TryUpdateStatusAsync(Guid reportId, long expectedVersion, ReportStatus status,
        DateTimeOffset updatedAtUtc, CancellationToken cancellationToken = default);
    Task<List<MunicipalCase>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<MunicipalCase?> GetByReportIdAsync(Guid reportId, CancellationToken cancellationToken = default);
    Task AddAsync(MunicipalCase entity, CancellationToken cancellationToken = default);
    Task UpdateAsync(MunicipalCase entity, CancellationToken cancellationToken = default);
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
