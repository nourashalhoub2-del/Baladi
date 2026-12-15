using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Models;
using Baladi.SharedContracts.Enums;
using Microsoft.EntityFrameworkCore;

namespace Baladi.MunicipalityDesk.Repositories;

public class CaseRepository : ICaseRepository
{
    private readonly MunicipalityDbContext _context;

    public CaseRepository(MunicipalityDbContext context)
    {
        _context = context;
    }

    public Task<List<MunicipalCase>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        return _context.Cases
            .AsNoTracking()
            .Select(entity => new MunicipalCase
            {
                ReportId = entity.ReportId,
                CaseNumber = entity.CaseNumber,
                Category = entity.Category,
                Department = entity.Department,
                Description = entity.Description,
                Location = entity.Location,
                Status = entity.Status,
                Version = entity.Version,
                CreatedAtUtc = entity.CreatedAtUtc,
                UpdatedAtUtc = entity.UpdatedAtUtc,
                Priority = entity.Priority,
                DepartmentName = entity.DepartmentName,
                AssignedStaffName = entity.AssignedStaffName,
                CrewName = entity.CrewName,
                ScheduledForUtc = entity.ScheduledForUtc,
                SlaDueAtUtc = entity.SlaDueAtUtc,
                ResolvedAtUtc = entity.ResolvedAtUtc,
                DepartmentId = entity.DepartmentId,
                AssignedStaffId = entity.AssignedStaffId,
                CrewId = entity.CrewId,
            })
            .OrderByDescending(entity => entity.CreatedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public Task<MunicipalCase?> GetByReportIdAsync(Guid reportId, CancellationToken cancellationToken = default)
    {
        return _context.Cases
            .AsNoTracking()
            .SingleOrDefaultAsync(entity => entity.ReportId == reportId, cancellationToken);
    }

    public async Task AddAsync(MunicipalCase entity, CancellationToken cancellationToken = default)
    {
        await _context.Cases.AddAsync(entity, cancellationToken);
    }

    public async Task<bool> TryUpdateStatusAsync(Guid reportId, long expectedVersion, ReportStatus status,
        DateTimeOffset updatedAtUtc, CancellationToken cancellationToken = default)
    {
        // Conditional UPDATE participates in the caller transaction when saving an outbox event.
        var affected = await _context.Cases
            .Where(item => item.ReportId == reportId && item.Version == expectedVersion)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.ResolvedAtUtc,
                    item => status == ReportStatus.Resolved && item.Status != ReportStatus.Resolved
                        ? (DateTimeOffset?)updatedAtUtc : item.ResolvedAtUtc)
                .SetProperty(item => item.Status, status)
                .SetProperty(item => item.Version, expectedVersion + 1)
                .SetProperty(item => item.UpdatedAtUtc, (DateTimeOffset?)updatedAtUtc), cancellationToken);
        return affected == 1;
    }

    public async Task<bool> TryApplyCitizenDetailsAsync(Guid reportId, long expectedVersion, string category,
        string description, string location, long newVersion, DateTimeOffset updatedAtUtc,
        CancellationToken cancellationToken = default)
    {
        var department = Baladi.SharedContracts.DepartmentCatalog.ResolveDepartment(category);
        var affected = await _context.Cases
            .Where(item => item.ReportId == reportId
                && item.Version == expectedVersion
                && item.Status == ReportStatus.Submitted)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.Category, category)
                .SetProperty(item => item.Department, department)
                .SetProperty(item => item.Description, description)
                .SetProperty(item => item.Location, location)
                .SetProperty(item => item.Version, newVersion)
                .SetProperty(item => item.UpdatedAtUtc, (DateTimeOffset?)updatedAtUtc), cancellationToken);
        return affected == 1;
    }

    public async Task<bool> TryApplyCitizenCancellationAsync(Guid reportId, long expectedVersion, long newVersion,
        DateTimeOffset updatedAtUtc, CancellationToken cancellationToken = default)
    {
        var affected = await _context.Cases
            .Where(item => item.ReportId == reportId
                && item.Version == expectedVersion
                && item.Status == ReportStatus.Submitted)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.Status, ReportStatus.Cancelled)
                .SetProperty(item => item.Version, newVersion)
                .SetProperty(item => item.UpdatedAtUtc, (DateTimeOffset?)updatedAtUtc), cancellationToken);
        return affected == 1;
    }

    public async Task UpdateAsync(MunicipalCase entity, CancellationToken cancellationToken = default)
    {
        var existing = await _context.Cases.FindAsync(
            new object[] { entity.ReportId }, cancellationToken);

        if (existing is null)
        {
            throw new KeyNotFoundException($"MunicipalCase '{entity.ReportId}' was not found.");
        }

        _context.Entry(existing).CurrentValues.SetValues(entity);
    }

    // Add and Update stage changes. Only this method writes them to the database.
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return _context.SaveChangesAsync(cancellationToken);
    }
}
