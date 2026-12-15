using Baladi.CitizenPortal.Models;
using Baladi.SharedContracts.Messages;

namespace Baladi.CitizenPortal.Repositories;

public interface IReportRepository
{
    Task<bool> TryApplyStatusAsync(CaseStatusChanged message, long expectedVersion,
        CancellationToken cancellationToken = default);
    Task<List<Report>> GetAllForCitizenAsync(string citizenUserId, CancellationToken cancellationToken = default);
    Task<Report?> GetByReportIdForCitizenAsync(Guid reportId, string citizenUserId,
        CancellationToken cancellationToken = default);
    Task<Report?> GetByReportIdAsync(Guid reportId, CancellationToken cancellationToken = default);
    Task AddAsync(Report entity, CancellationToken cancellationToken = default);
    Task UpdateAsync(Report entity, CancellationToken cancellationToken = default);
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    Task<bool> TryUpdateDetailsForCitizenAsync(Guid reportId, string citizenUserId, long expectedVersion,
        string category, string description, string location, DateTimeOffset updatedAtUtc,
        CancellationToken cancellationToken = default);

    Task<bool> TryCancelForCitizenAsync(Guid reportId, string citizenUserId, long expectedVersion,
        DateTimeOffset updatedAtUtc, CancellationToken cancellationToken = default);
}
