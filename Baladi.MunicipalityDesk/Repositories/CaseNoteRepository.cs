using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Models;
using Microsoft.EntityFrameworkCore;

namespace Baladi.MunicipalityDesk.Repositories;

public sealed class CaseNoteRepository : ICaseNoteRepository
{
    private readonly MunicipalityDbContext _context;

    public CaseNoteRepository(MunicipalityDbContext context) => _context = context;

    public Task<List<CaseNote>> GetForReportAsync(Guid reportId, CancellationToken cancellationToken = default)
    {
        return _context.CaseNotes
            .AsNoTracking()
            .Where(note => note.ReportId == reportId)
            .OrderBy(note => note.CreatedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(CaseNote note, CancellationToken cancellationToken = default)
    {
        await _context.CaseNotes.AddAsync(note, cancellationToken);
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return _context.SaveChangesAsync(cancellationToken);
    }
}