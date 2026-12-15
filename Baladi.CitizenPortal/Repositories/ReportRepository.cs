using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Models;
using Baladi.SharedContracts.Enums;
using Baladi.SharedContracts.Messages;
using Microsoft.EntityFrameworkCore;

namespace Baladi.CitizenPortal.Repositories;

public class ReportRepository : IReportRepository
{
    private readonly CitizenDbContext _context;

    public ReportRepository(CitizenDbContext context)
    {
        _context = context;
    }

    public Task<List<Report>> GetAllForCitizenAsync(string citizenUserId,
        CancellationToken cancellationToken = default)
    {
        return _context.Reports
            .AsNoTracking()
            .Where(entity => entity.CitizenUserId == citizenUserId)
            .Select(entity => new Report
            {
                ReportId = entity.ReportId,
                CaseNumber = entity.CaseNumber,
                Category = entity.Category,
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
                CitizenUserId = entity.CitizenUserId,
            })
            .OrderByDescending(entity => entity.CreatedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public Task<Report?> GetByReportIdForCitizenAsync(Guid reportId, string citizenUserId,
        CancellationToken cancellationToken = default)
    {
        return _context.Reports
            .AsNoTracking()
            .SingleOrDefaultAsync(entity => entity.ReportId == reportId && entity.CitizenUserId == citizenUserId,
                cancellationToken);
    }

    public Task<Report?> GetByReportIdAsync(Guid reportId, CancellationToken cancellationToken = default)
    {
        return _context.Reports
            .AsNoTracking()
            .SingleOrDefaultAsync(entity => entity.ReportId == reportId, cancellationToken);
    }

    public async Task AddAsync(Report entity, CancellationToken cancellationToken = default)
    {
        await _context.Reports.AddAsync(entity, cancellationToken);
    }

    public async Task<bool> TryApplyStatusAsync(CaseStatusChanged message, long expectedVersion,
        CancellationToken cancellationToken = default)
    {
        // Compare-and-swap prevents a reader holding an old snapshot from overwriting a newer event.
        var affected = await _context.Reports
            .Where(item => item.ReportId == message.ReportId && item.CaseNumber == message.CaseNumber
                && item.Version == expectedVersion && item.Version < message.Version)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.Priority, item => message.HasManagementSnapshot ? message.Priority : item.Priority)
                .SetProperty(item => item.DepartmentName, item => message.HasManagementSnapshot ? message.DepartmentName : item.DepartmentName)
                .SetProperty(item => item.AssignedStaffName, item => message.HasManagementSnapshot ? message.AssignedStaffName : item.AssignedStaffName)
                .SetProperty(item => item.CrewName, item => message.HasManagementSnapshot ? message.CrewName : item.CrewName)
                .SetProperty(item => item.ScheduledForUtc, item => message.HasManagementSnapshot ? message.ScheduledForUtc : item.ScheduledForUtc)
                .SetProperty(item => item.SlaDueAtUtc, item => message.HasManagementSnapshot ? message.SlaDueAtUtc : item.SlaDueAtUtc)
                .SetProperty(item => item.ResolvedAtUtc, item => message.HasManagementSnapshot ? message.ResolvedAtUtc : item.ResolvedAtUtc)
                .SetProperty(item => item.Category, item => message.Category ?? item.Category)
                .SetProperty(item => item.Description, item => message.Description ?? item.Description)
                .SetProperty(item => item.Location, item => message.Location ?? item.Location)
                .SetProperty(item => item.Status, message.Status)
                .SetProperty(item => item.Version, message.Version)
                .SetProperty(item => item.UpdatedAtUtc, (DateTimeOffset?)message.UpdatedAtUtc), cancellationToken);
        return affected == 1;
    }

    public async Task UpdateAsync(Report entity, CancellationToken cancellationToken = default)
    {
        var existing = await _context.Reports.FindAsync(
            new object[] { entity.ReportId }, cancellationToken);

        if (existing is null)
        {
            throw new KeyNotFoundException($"Report '{entity.ReportId}' was not found.");
        }

        _context.Entry(existing).CurrentValues.SetValues(entity);
    }

    // Add and Update stage changes. Only this method writes them to the database.
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return _context.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> TryUpdateDetailsForCitizenAsync(Guid reportId, string citizenUserId, long expectedVersion,
        string category, string description, string location, DateTimeOffset updatedAtUtc,
        CancellationToken cancellationToken = default)
    {
        var newVersion = expectedVersion + 1;
        var affected = await _context.Reports
            .Where(item => item.ReportId == reportId
                && item.CitizenUserId == citizenUserId
                && item.Version == expectedVersion
                && item.Status == ReportStatus.Submitted)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.Category, category)
                .SetProperty(item => item.Description, description)
                .SetProperty(item => item.Location, location)
                .SetProperty(item => item.Version, newVersion)
                .SetProperty(item => item.UpdatedAtUtc, (DateTimeOffset?)updatedAtUtc), cancellationToken);
        return affected == 1;
    }

    public async Task<bool> TryCancelForCitizenAsync(Guid reportId, string citizenUserId, long expectedVersion,
        DateTimeOffset updatedAtUtc, CancellationToken cancellationToken = default)
    {
        var newVersion = expectedVersion + 1;
        var affected = await _context.Reports
            .Where(item => item.ReportId == reportId
                && item.CitizenUserId == citizenUserId
                && item.Version == expectedVersion
                && item.Status == ReportStatus.Submitted)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(item => item.Status, ReportStatus.Cancelled)
                .SetProperty(item => item.Version, newVersion)
                .SetProperty(item => item.UpdatedAtUtc, (DateTimeOffset?)updatedAtUtc), cancellationToken);
        return affected == 1;
    }
}
