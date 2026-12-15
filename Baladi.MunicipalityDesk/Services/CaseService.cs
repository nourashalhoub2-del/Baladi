using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Repositories;
using Baladi.SharedContracts;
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
    private readonly ICaseHistoryService _history;
    private readonly IStaffRealtimeNotifier _notifier;
    private readonly ILogger<CaseService> _logger;

    public CaseService(ICaseRepository repository, MunicipalityDbContext context,
        IOptions<RabbitMqOptions> options, ICaseHistoryService history, IStaffRealtimeNotifier notifier,
        ILogger<CaseService> logger)
    {
        _repository = repository;
        _context = context;
        _options = options.Value;
        _history = history;
        _notifier = notifier;
        _logger = logger;
    }

    public IReadOnlyList<ReportStatus> GetAllowedNextStatuses(ReportStatus status) => status switch
    {
        ReportStatus.Submitted => [ReportStatus.UnderReview, ReportStatus.Rejected],
        ReportStatus.UnderReview => [ReportStatus.Assigned, ReportStatus.Rejected],
        ReportStatus.Assigned => [ReportStatus.InProgress],
        ReportStatus.InProgress => [ReportStatus.Resolved],
        ReportStatus.Resolved => [ReportStatus.Closed],
        ReportStatus.Cancelled => [],
        ReportStatus.Closed => [],
        ReportStatus.Rejected => [],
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
        if (newStatus is ReportStatus.Assigned or ReportStatus.InProgress
            && (existing.DepartmentId is null || (existing.AssignedStaffId is null && existing.CrewId is null)))
            throw new ValidationException("Choose a department and an employee or crew in Manage case before assigning work.");
        if (existing.Version == long.MaxValue)
        {
            throw new ValidationException("The case version cannot be incremented further.");
        }

        var previousStatus = existing.Status;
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
        if (newStatus == ReportStatus.Resolved) existing.ResolvedAtUtc = updatedAtUtc;
        var message = CaseSnapshot.Create(existing, Guid.NewGuid());

        _context.OutboxMessages.Add(new OutboxMessage
        {
            MessageId = message.MessageId, MessageType = nameof(CaseStatusChanged),
            RoutingKey = _options.CaseStatusChangedRoutingKey, Payload = JsonSerializer.Serialize(message),
            CreatedAtUtc = updatedAtUtc
        });
        await _history.RecordAsync(existing.ReportId, CaseHistoryEventTypes.StatusChanged,
            previousStatus.ToString(), newStatus.ToString(), null, null,
            "Municipal status updated", updatedAtUtc, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await _notifier.NotifyCaseUpdatedAsync(existing.ReportId, existing.CaseNumber, newStatus.ToString(),
            cancellationToken);
        await _notifier.NotifyDashboardRefreshAsync(cancellationToken);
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
            Department = DepartmentCatalog.ResolveDepartment(message.Category),
            Description = message.Description,
            Location = message.Location,
            Status = ReportStatus.Submitted,
            Version = 0,
            CreatedAtUtc = message.CreatedAtUtc,
            UpdatedAtUtc = null,
            SlaDueAtUtc = message.CreatedAtUtc.AddHours(72),
            PhotoContent = message.PhotoContent,
            PhotoContentType = Baladi.SharedContracts.ReportPhoto.Validate(message.PhotoContent)
        };

        await _repository.AddAsync(municipalCase, cancellationToken);
        await _history.RecordAsync(municipalCase.ReportId, CaseHistoryEventTypes.CaseReceived, null,
            ReportStatus.Submitted.ToString(), null, null, "Case received from citizen portal",
            message.CreatedAtUtc, cancellationToken);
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

    public Task<string> ApplyReportDetailsChangedAsync(ReportDetailsChanged message,
        CancellationToken cancellationToken = default)
    {
        ValidateDetailsMessage(message);
        return ApplyCitizenRequestAsync(message.MessageId, message.ReportId, message.CaseNumber,
            message.Version - 1, message, cancellationToken);
    }

    public Task<string> ApplyReportCancelledAsync(ReportCancelled message,
        CancellationToken cancellationToken = default)
    {
        ValidateCancelledMessage(message);
        return ApplyCitizenRequestAsync(message.MessageId, message.ReportId, message.CaseNumber,
            message.Version - 1, null, cancellationToken);
    }

    private async Task<string> ApplyCitizenRequestAsync(Guid requestId, Guid reportId, string caseNumber,
        long expectedVersion, ReportDetailsChanged? details, CancellationToken token)
    {
        // Response identity also acts as the durable inbox receipt. Retain these rows for deduplication.
        if (await _context.OutboxMessages.AnyAsync(x => x.MessageId == requestId, token))
            return "Duplicate";

        var current = await _repository.GetByReportIdAsync(reportId, token)
            ?? throw new InvalidOperationException("Creation has not arrived yet; retry the request.");
        if (current.CaseNumber != caseNumber)
            throw new ValidationException("Case number does not match.");
        if (current.Version == long.MaxValue)
            throw new ValidationException("Case version exhausted.");

        // Municipality alone assigns committed versions. A stale request gets a fresh snapshot,
        // even when rejected, so both applications converge after simultaneous user actions.
        var accepted = current.Version == expectedVersion && current.Status == ReportStatus.Submitted;
        var version = current.Version + 1;
        var now = DateTimeOffset.UtcNow;
        if (current.UpdatedAtUtc is { } previous && now < previous) now = previous;
        var nextStatus = accepted && details is null ? ReportStatus.Cancelled : current.Status;
        await using var transaction = await _context.Database.BeginTransactionAsync(token);
        bool saved;
        if (accepted && details is not null)
            saved = await _repository.TryApplyCitizenDetailsAsync(reportId, current.Version, details.Category,
                details.Description, details.Location, version, now, token);
        else if (accepted)
            saved = await _repository.TryApplyCitizenCancellationAsync(reportId, current.Version, version, now, token);
        else
            saved = await _repository.TryUpdateStatusAsync(reportId, current.Version, current.Status, now, token);
        if (!saved)
            throw new DbUpdateConcurrencyException("Case changed while processing request; retry.");

        var previousStatus = current.Status;
        if (accepted && details is not null)
        {
            current.Category = details.Category; current.Description = details.Description; current.Location = details.Location;
            current.Department = DepartmentCatalog.ResolveDepartment(details.Category);
        }
        current.Status = nextStatus; current.Version = version; current.UpdatedAtUtc = now;
        var response = CaseSnapshot.Create(current, requestId);
        _context.OutboxMessages.Add(new OutboxMessage
        {
            MessageId = requestId, MessageType = nameof(CaseStatusChanged),
            RoutingKey = _options.CaseStatusChangedRoutingKey,
            Payload = JsonSerializer.Serialize(response), CreatedAtUtc = now
        });
        await _history.RecordAsync(reportId,
            accepted ? (details is null ? CaseHistoryEventTypes.CancelledByCitizen : CaseHistoryEventTypes.DetailsChangedByCitizen)
                : "CitizenRequestRejected",
            previousStatus.ToString(), nextStatus.ToString(), null, null,
            accepted ? "Citizen request accepted" : "Citizen request rejected: case changed or processing already started",
            now, token);
        await _context.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return accepted ? "Applied" : "Rejected";
    }

    private static void ValidateDetailsMessage(ReportDetailsChanged message)
    {
        if (message.MessageId == Guid.Empty || message.ReportId == Guid.Empty || message.Version < 1)
        {
            throw new ValidationException("ReportDetailsChanged has invalid identifiers or version.");
        }

        ValidateText(message.CaseNumber, 50, nameof(message.CaseNumber));
        ValidateText(message.Category, 100, nameof(message.Category));
        ValidateText(message.Description, 2000, nameof(message.Description));
        ValidateText(message.Location, 500, nameof(message.Location));
        if (!AllowedCategories.Contains(message.Category))
        {
            throw new ValidationException("Category is not supported.");
        }
    }

    private static void ValidateCancelledMessage(ReportCancelled message)
    {
        if (message.MessageId == Guid.Empty || message.ReportId == Guid.Empty || message.Version < 1)
        {
            throw new ValidationException("ReportCancelled has invalid identifiers or version.");
        }

        ValidateText(message.CaseNumber, 50, nameof(message.CaseNumber));
    }

    private static void ValidateMessage(ReportCreated message)
    {
        Baladi.SharedContracts.ReportPhoto.Validate(message.PhotoContent);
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
