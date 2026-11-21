using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Repositories;
using Baladi.SharedContracts.Enums;
using Baladi.SharedContracts.Messages;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Baladi.MunicipalityDesk.Messaging;
using Microsoft.Extensions.Options;

namespace Baladi.MunicipalityDesk.Services;

public class CaseService : ICaseService
{
    private static readonly HashSet<string> AllowedCategories = new(StringComparer.Ordinal)
    {
        "Pothole", "Noise Complaint", "Missed Garbage Collection",
        "Broken Streetlight", "Water Leak", "Other"
    };

    private readonly ICaseRepository _repository;
    private readonly MunicipalityDbContext _context;
    private readonly RabbitMqOptions _options;
    private readonly ILogger<CaseService> _logger;

    public CaseService(ICaseRepository repository, MunicipalityDbContext context,
        IOptions<RabbitMqOptions> options, ILogger<CaseService> logger)
    {
        _repository = repository;
        _context = context;
        _options = options.Value;
        _logger = logger;
    }

    public IReadOnlyList<ReportStatus> GetAllowedNextStatuses(ReportStatus status) => status switch
    {
        ReportStatus.Submitted => [ReportStatus.UnderReview, ReportStatus.Rejected],
        ReportStatus.UnderReview => [ReportStatus.Assigned, ReportStatus.Rejected],
        ReportStatus.Assigned => [ReportStatus.InProgress],
        ReportStatus.InProgress => [ReportStatus.Resolved],
        ReportStatus.Resolved => [ReportStatus.Closed],
        _ => []
    };

    public async Task<UpdateCaseStatusResult> UpdateStatusAsync(Guid reportId, ReportStatus newStatus,
        long expectedVersion, CancellationToken cancellationToken = default)
    {
        if (reportId == Guid.Empty || !Enum.IsDefined(newStatus) || expectedVersion < 0)
        {
            throw new ValidationException("The case, status, or expected version is invalid.");
        }

        var existing = await _repository.GetByReportIdAsync(reportId, cancellationToken)
            ?? throw new KeyNotFoundException("This municipal case no longer exists.");
        if (existing.Version != expectedVersion)
        {
            throw new DbUpdateConcurrencyException("Another employee changed this case. Review the current status and try again.");
        }
        if (!GetAllowedNextStatuses(existing.Status).Contains(newStatus))
        {
            throw new ValidationException($"Changing status from {existing.Status} to {newStatus} is not allowed.");
        }
        if (existing.Version == long.MaxValue)
        {
            throw new ValidationException("The case version cannot be incremented further.");
        }

        // Include the immediate conditional UPDATE and outbox INSERT in one SQL transaction.
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var updatedAtUtc = DateTimeOffset.UtcNow;
        if (!await _repository.TryUpdateStatusAsync(reportId, expectedVersion, newStatus, updatedAtUtc, cancellationToken))
        {
            throw new DbUpdateConcurrencyException("Another employee changed this case. Review the current status and try again.");
        }

        existing.Status = newStatus;
        existing.Version = expectedVersion + 1;
        existing.UpdatedAtUtc = updatedAtUtc;
        var message = new CaseStatusChanged
        {
            MessageId = Guid.NewGuid(), ReportId = existing.ReportId, CaseNumber = existing.CaseNumber,
            Status = existing.Status, Version = existing.Version, UpdatedAtUtc = updatedAtUtc
        };

        _context.OutboxMessages.Add(new OutboxMessage
        {
            MessageId = message.MessageId, MessageType = nameof(CaseStatusChanged),
            RoutingKey = _options.CaseStatusChangedRoutingKey, Payload = JsonSerializer.Serialize(message),
            CreatedAtUtc = updatedAtUtc
        });
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        _logger.LogInformation("Status version {Version} and outbox event {MessageId} saved atomically; synchronization pending.",
            message.Version, message.MessageId);
        return new UpdateCaseStatusResult(existing, message.MessageId);
    }

    public async Task<bool> CreateFromReportAsync(
        ReportCreated message, CancellationToken cancellationToken = default)
    {
        ValidateMessage(message);

        var existing = await _repository.GetByReportIdAsync(message.ReportId, cancellationToken);
        if (existing is not null)
        {
            EnsureSameReport(existing, message);
            return false;
        }

        var municipalCase = new MunicipalCase
        {
            ReportId = message.ReportId,
            CaseNumber = message.CaseNumber,
            Category = message.Category,
            Description = message.Description,
            Location = message.Location,
            Status = ReportStatus.Submitted,
            Version = 0,
            CreatedAtUtc = message.CreatedAtUtc,
            UpdatedAtUtc = null
        };

        await _repository.AddAsync(municipalCase, cancellationToken);
        try
        {
            await _repository.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
        {
            // Another consumer may have inserted the same report after our first lookup.
            // Re-read from SQL Server; do not assume that every uniqueness error is a duplicate.
            existing = await _repository.GetByReportIdAsync(message.ReportId, cancellationToken);
            if (existing is null)
            {
                throw new ValidationException(
                    "The case number is already assigned to a different report.", exception);
            }

            EnsureSameReport(existing, message);
            return false;
        }
    }

    public Task<List<MunicipalCase>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        return _repository.GetAllAsync(cancellationToken);
    }

    public Task<MunicipalCase?> GetByReportIdAsync(
        Guid reportId, CancellationToken cancellationToken = default)
    {
        return _repository.GetByReportIdAsync(reportId, cancellationToken);
    }

    private static void ValidateMessage(ReportCreated message)
    {
        if (message.MessageId == Guid.Empty || message.ReportId == Guid.Empty)
        {
            throw new ValidationException("MessageId and ReportId must be non-empty GUIDs.");
        }

        ValidateText(message.CaseNumber, 50, nameof(message.CaseNumber));
        ValidateText(message.Category, 100, nameof(message.Category));
        ValidateText(message.Description, 2000, nameof(message.Description));
        ValidateText(message.Location, 500, nameof(message.Location));

        if (message.CaseNumber != message.CaseNumber.Trim())
        {
            throw new ValidationException("CaseNumber must not contain surrounding whitespace.");
        }

        if (!AllowedCategories.Contains(message.Category))
        {
            throw new ValidationException("Category is not one of the supported report categories.");
        }

        if (message.CreatedAtUtc == default
            || message.CreatedAtUtc.Offset != TimeSpan.Zero
            || message.CreatedAtUtc > DateTimeOffset.UtcNow.AddMinutes(5))
        {
            throw new ValidationException("CreatedAtUtc must be a valid UTC creation time, not in the future.");
        }
    }

    private static void ValidateText(string? value, int maximumLength, string propertyName)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maximumLength)
        {
            throw new ValidationException(
                $"{propertyName} is required and must be {maximumLength} characters or fewer.");
        }
    }

    private static void EnsureSameReport(MunicipalCase existing, ReportCreated message)
    {
        if (existing.CaseNumber != message.CaseNumber
            || existing.Category != message.Category
            || existing.Description != message.Description
            || existing.Location != message.Location
            || existing.CreatedAtUtc != message.CreatedAtUtc)
        {
            throw new ValidationException(
                "Conflicting ReportCreated message: this ReportId already has different report data.");
        }

        // Never update Status, Version, or UpdatedAtUtc when processing a duplicate.
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException exception)
    {
        return exception.InnerException is SqlException sqlException
            && sqlException.Errors.Cast<SqlError>().Any(error => error.Number is 2601 or 2627);
    }
}
