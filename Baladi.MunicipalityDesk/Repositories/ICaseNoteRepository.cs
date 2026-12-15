using Baladi.MunicipalityDesk.Models;

namespace Baladi.MunicipalityDesk.Repositories;

public interface ICaseNoteRepository
{
    Task<List<CaseNote>> GetForReportAsync(Guid reportId, CancellationToken cancellationToken = default);
    Task AddAsync(CaseNote note, CancellationToken cancellationToken = default);
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}