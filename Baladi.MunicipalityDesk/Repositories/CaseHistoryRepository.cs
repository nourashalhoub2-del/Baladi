using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Models;
using Microsoft.EntityFrameworkCore;

namespace Baladi.MunicipalityDesk.Repositories;

public sealed class CaseHistoryRepository : ICaseHistoryRepository
{
    private readonly MunicipalityDbContext _context;

    public CaseHistoryRepository(MunicipalityDbContext context) => _context = context;

    public Task<List<CaseHistoryEntry>> GetForReportAsync(Guid reportId, CancellationToken cancellationToken = default)
    {
        return _context.CaseHistory
            .AsNoTracking()
            .Where(entry => entry.ReportId == reportId)
            .OrderBy(entry => entry.OccurredAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(CaseHistoryEntry entry, CancellationToken cancellationToken = default)
    {
        await _context.CaseHistory.AddAsync(entry, cancellationToken);
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return _context.SaveChangesAsync(cancellationToken);
    }
}