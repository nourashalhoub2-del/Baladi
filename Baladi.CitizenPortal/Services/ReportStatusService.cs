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
            || !Enum.IsDefined(message.Status)
            || message.Version < 1 || message.UpdatedAtUtc == default
            || message.UpdatedAtUtc.Offset != TimeSpan.Zero
            || message.UpdatedAtUtc > DateTimeOffset.UtcNow.AddMinutes(5))
        {
            throw new ValidationException("CaseStatusChanged has an invalid identifier, case number, status, version, or UTC timestamp.");
        }

        if (message.HasManagementSnapshot && (!Enum.IsDefined(message.Priority)
            || message.DepartmentName?.Length > 100 || message.CrewName?.Length > 100
            || message.AssignedStaffName?.Length > 200))
            throw new ValidationException("Invalid management snapshot.");

        var hasSnapshot = message.Category is not null || message.Description is not null || message.Location is not null;
        if (hasSnapshot && (string.IsNullOrWhiteSpace(message.Category) || message.Category.Length > 100
            || string.IsNullOrWhiteSpace(message.Description) || message.Description.Length > 2000
            || string.IsNullOrWhiteSpace(message.Location) || message.Location.Length > 500))
            throw new ValidationException("Incomplete or invalid case snapshot.");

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
                if (message.Status != report.Status || message.UpdatedAtUtc != report.UpdatedAtUtc
                    || (hasSnapshot && (message.Category != report.Category
                        || message.Description != report.Description || message.Location != report.Location))
                    || (message.HasManagementSnapshot && (message.Priority != report.Priority
                        || message.DepartmentName != report.DepartmentName || message.AssignedStaffName != report.AssignedStaffName
                        || message.CrewName != report.CrewName || message.ScheduledForUtc != report.ScheduledForUtc
                        || message.SlaDueAtUtc != report.SlaDueAtUtc || message.ResolvedAtUtc != report.ResolvedAtUtc)))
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
