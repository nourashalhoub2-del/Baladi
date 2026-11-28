using System.ComponentModel.DataAnnotations;
using Baladi.CitizenPortal.Repositories;
using Baladi.SharedContracts.Enums;
using Baladi.SharedContracts.Messages;
using Microsoft.EntityFrameworkCore;

namespace Baladi.CitizenPortal.Services;

public sealed class ReportStatusService : IReportStatusService
{
    private readonly IReportRepository _repository;
    private readonly ICitizenRealtimeNotifier _notifier;

    public ReportStatusService(IReportRepository repository, ICitizenRealtimeNotifier notifier)
    {
        _repository = repository;
        _notifier = notifier;
    }

    public async Task<bool> ApplyAsync(CaseStatusChanged message, CancellationToken cancellationToken = default)
        => await ProcessAsync(message, cancellationToken) == StatusProcessingResult.Applied;

    public async Task<StatusProcessingResult> ProcessAsync(CaseStatusChanged message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.MessageId == Guid.Empty || message.ReportId == Guid.Empty
            || string.IsNullOrWhiteSpace(message.CaseNumber) || message.CaseNumber.Length > 50
            || message.CaseNumber != message.CaseNumber.Trim()
            || !Enum.IsDefined(message.Status) || message.Status == ReportStatus.Submitted
            || message.Version < 1 || message.UpdatedAtUtc == default
            || message.UpdatedAtUtc.Offset != TimeSpan.Zero
            || message.UpdatedAtUtc > DateTimeOffset.UtcNow.AddMinutes(5))
        {
            throw new ValidationException("CaseStatusChanged has an invalid identifier, case number, status, version, or UTC timestamp.");
        }

        for (var attempt = 0; attempt < 3; attempt++)
        {
            var report = await _repository.GetByReportIdAsync(message.ReportId, cancellationToken)
                ?? throw new KeyNotFoundException($"Report {message.ReportId} is missing; retain this event for investigation.");
            if (report.CaseNumber != message.CaseNumber || message.UpdatedAtUtc < report.CreatedAtUtc)
            {
                throw new ValidationException("Case number does not match or update time precedes report creation.");
            }
            if (message.Version < report.Version)
            {
                return StatusProcessingResult.Outdated;
            }
            if (message.Version == report.Version)
            {
                if (message.Status != report.Status || message.UpdatedAtUtc != report.UpdatedAtUtc)
                {
                    throw new ValidationException("Conflicting status event: the same version has different status or timestamp.");
                }
                return StatusProcessingResult.Duplicate;
            }
            if (report.UpdatedAtUtc.HasValue && message.UpdatedAtUtc < report.UpdatedAtUtc.Value)
            {
                throw new ValidationException("A newer version cannot have an earlier update timestamp.");
            }

            // The municipality is authoritative. A newer resulting status may skip missing versions.
            if (await _repository.TryApplyStatusAsync(message, report.Version, cancellationToken))
            {
                await _notifier.NotifyReportStatusChangedAsync(
                    report.CitizenUserId, report.ReportId, report.CaseNumber, message.Status, message.Version,
                    cancellationToken);
                return StatusProcessingResult.Applied;
            }
            // Another scope changed the row. Read again before deciding whether this event is stale.
        }
        throw new DbUpdateConcurrencyException("Concurrent status processing did not settle; retry with a fresh scope.");
    }
}
