using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

// Verification-only doubles. Keep EF's real model/change tracker for outbox assertions,
// but replace transaction I/O and SaveChanges so this suite never opens SQL connections.
// This checks service coordination; it does not prove SQL Server's transaction behavior.
sealed class VerificationDbContext(CaseRepo repository) : MunicipalityDbContext(
    new DbContextOptionsBuilder<MunicipalityDbContext>()
        .UseSqlServer("Server=unused;Database=unused;Integrated Security=true").Options)
{
    private DatabaseFacade? _database;
    public override DatabaseFacade Database => _database ??= new VerificationDatabase(this, repository);
    public VerificationTransaction? ActiveTransaction { get; set; }
    public List<OutboxMessage> CommittedMessages { get; } = [];
    public int TransactionsBegun, TransactionsCommitted, TransactionsRolledBack, SaveCalls;
    public bool FailOutboxSave, FailCommit, SavedInsideTransaction;

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SaveCalls++;
        var transaction = ActiveTransaction ?? throw new InvalidOperationException("Outbox save outside transaction");
        SavedInsideTransaction = true;
        if (FailOutboxSave) throw new DbUpdateException("Synthetic outbox save failure");
        transaction.Messages.AddRange(ChangeTracker.Entries<OutboxMessage>()
            .Where(entry => entry.State == EntityState.Added).Select(entry => entry.Entity));
        return Task.FromResult(transaction.Messages.Count);
    }
}

sealed class VerificationDatabase(VerificationDbContext context, CaseRepo repository) : DatabaseFacade(context)
{
    public override Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (context.ActiveTransaction is not null) throw new InvalidOperationException("Nested verification transaction");
        var row = repository.Row;
        repository.PendingRow = new MunicipalCase
        {
            ReportId = row.ReportId, CaseNumber = row.CaseNumber, Category = row.Category, Department = row.Department,
            Description = row.Description, Location = row.Location, Status = row.Status,
            Version = row.Version, CreatedAtUtc = row.CreatedAtUtc, UpdatedAtUtc = row.UpdatedAtUtc
        };
        context.TransactionsBegun++;
        context.ActiveTransaction = new VerificationTransaction(context, repository);
        return Task.FromResult<IDbContextTransaction>(context.ActiveTransaction);
    }
}

sealed class VerificationTransaction(VerificationDbContext context, CaseRepo repository) : IDbContextTransaction
{
    private bool _finished;
    public Guid TransactionId { get; } = Guid.NewGuid();
    public List<OutboxMessage> Messages { get; } = [];

    public void Commit()
    {
        if (_finished) throw new InvalidOperationException("Transaction already finished");
        if (context.FailCommit) throw new InvalidOperationException("Synthetic failure before commit");
        repository.Row = repository.PendingRow ?? throw new InvalidOperationException("Missing staged status");
        context.CommittedMessages.AddRange(Messages);
        context.ChangeTracker.AcceptAllChanges();
        context.TransactionsCommitted++;
        Finish();
    }

    public Task CommitAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Commit();
        return Task.CompletedTask;
    }

    public void Rollback()
    {
        if (_finished) return;
        context.ChangeTracker.Clear();
        context.TransactionsRolledBack++;
        Finish();
    }

    public Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Rollback();
        return Task.CompletedTask;
    }

    private void Finish()
    {
        _finished = true;
        repository.PendingRow = null;
        context.ActiveTransaction = null;
    }

    public void Dispose() => Rollback();
    public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
}
