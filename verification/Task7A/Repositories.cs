using System.Collections.Concurrent;
using Baladi.SharedContracts.Enums;
using Baladi.SharedContracts.Messages;
using Baladi.CitizenPortal.Models;
using Baladi.MunicipalityDesk.Models;

// Verification-only repositories: no SQL Server settings or application code paths are altered.
public sealed class FaultPlan
{
    private readonly ConcurrentDictionary<Guid, int> _attempts = new();
    public ConcurrentDictionary<Guid, int> FailuresBeforeSuccess { get; } = new();
    public int Attempts(Guid id) => _attempts.GetValueOrDefault(id);
    public void Read(Guid id)
    {
        var attempt = _attempts.AddOrUpdate(id, 1, (_, count) => count + 1);
        if (FailuresBeforeSuccess.TryGetValue(id, out var failures) && attempt <= failures)
            throw new TimeoutException("Synthetic repository timeout; no SQL server is stopped.");
    }
}

public sealed class CaseState
{
    public object Gate { get; } = new();
    public Dictionary<Guid, MunicipalCase> Rows { get; } = new();
    public FaultPlan Faults { get; } = new();
}

public sealed class TestCaseRepository(CaseState state) : Baladi.MunicipalityDesk.Repositories.ICaseRepository
{
    private MunicipalCase? _pending;
    public Task<MunicipalCase?> GetByReportIdAsync(Guid id, CancellationToken ct = default)
    {
        state.Faults.Read(id);
        lock (state.Gate) return Task.FromResult(state.Rows.GetValueOrDefault(id));
    }
    public Task AddAsync(MunicipalCase item, CancellationToken ct = default) { _pending = item; return Task.CompletedTask; }
    public Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        lock (state.Gate) { state.Rows.Add(_pending!.ReportId, _pending!); return Task.FromResult(1); }
    }
    public Task<List<MunicipalCase>> GetAllAsync(CancellationToken ct = default) => throw new NotSupportedException();
    public Task UpdateAsync(MunicipalCase item, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<bool> TryUpdateStatusAsync(Guid id, long version, ReportStatus status, DateTimeOffset time, CancellationToken ct = default)
        => throw new NotSupportedException();
    public Task<bool> TryApplyCitizenDetailsAsync(Guid id, long version, string category, string description,
        string location, long newVersion, DateTimeOffset time, CancellationToken ct = default)
        => throw new NotSupportedException();
    public Task<bool> TryApplyCitizenCancellationAsync(Guid id, long version, long newVersion, DateTimeOffset time,
        CancellationToken ct = default)
        => throw new NotSupportedException();
}

public sealed class ReportState
{
    public object Gate { get; } = new();
    public Dictionary<Guid, Report> Rows { get; } = new();
    public FaultPlan Faults { get; } = new();
    public void Seed(Guid id, string caseNumber, string citizenUserId = "test-citizen-user")
    {
        lock (Gate) Rows.Add(id, new Report { ReportId = id, CitizenUserId = citizenUserId, CaseNumber = caseNumber,
            Category = "Other", Description = "Task 7A synthetic citizen complaint", Location = "Synthetic test location",
            CreatedAtUtc = DateTimeOffset.UtcNow.AddHours(-1) });
    }
}

public sealed class TestReportRepository(ReportState state) : Baladi.CitizenPortal.Repositories.IReportRepository
{
    public Task<Report?> GetByReportIdAsync(Guid id, CancellationToken ct = default)
    {
        state.Faults.Read(id);
        lock (state.Gate)
        {
            if (!state.Rows.TryGetValue(id, out var row)) return Task.FromResult<Report?>(null);
            return Task.FromResult<Report?>(new Report
            {
                ReportId = row.ReportId, CitizenUserId = row.CitizenUserId, CaseNumber = row.CaseNumber,
                Category = row.Category, Description = row.Description, Location = row.Location,
                CreatedAtUtc = row.CreatedAtUtc, UpdatedAtUtc = row.UpdatedAtUtc, Status = row.Status, Version = row.Version
            });
        }
    }

    public Task<Report?> GetByReportIdForCitizenAsync(Guid id, string citizenUserId, CancellationToken ct = default)
    {
        state.Faults.Read(id);
        lock (state.Gate)
        {
            if (!state.Rows.TryGetValue(id, out var row) || row.CitizenUserId != citizenUserId)
                return Task.FromResult<Report?>(null);
            return Task.FromResult<Report?>(new Report
            {
                ReportId = row.ReportId, CitizenUserId = row.CitizenUserId, CaseNumber = row.CaseNumber,
                Category = row.Category, Description = row.Description, Location = row.Location,
                CreatedAtUtc = row.CreatedAtUtc, UpdatedAtUtc = row.UpdatedAtUtc, Status = row.Status, Version = row.Version
            });
        }
    }
    public Task<bool> TryApplyStatusAsync(CaseStatusChanged message, long expectedVersion, CancellationToken ct = default)
    {
        lock (state.Gate)
        {
            var row = state.Rows[message.ReportId];
            if (row.Version != expectedVersion) return Task.FromResult(false);
            row.Status = message.Status; row.Version = message.Version; row.UpdatedAtUtc = message.UpdatedAtUtc;
            return Task.FromResult(true);
        }
    }
    public Task<List<Report>> GetAllForCitizenAsync(string citizenUserId, CancellationToken ct = default)
        => throw new NotSupportedException();
    public Task AddAsync(Report item, CancellationToken ct = default) => throw new NotSupportedException();
    public Task UpdateAsync(Report item, CancellationToken ct = default) => throw new NotSupportedException();
    public Task<int> SaveChangesAsync(CancellationToken ct = default) => throw new NotSupportedException();
    public Task<bool> TryUpdateDetailsForCitizenAsync(Guid id, string citizenUserId, long version, string category,
        string description, string location, DateTimeOffset time, CancellationToken ct = default)
        => throw new NotSupportedException();
    public Task<bool> TryCancelForCitizenAsync(Guid id, string citizenUserId, long version, DateTimeOffset time,
        CancellationToken ct = default)
        => throw new NotSupportedException();
}
