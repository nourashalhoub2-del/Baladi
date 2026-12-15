using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Repositories;

namespace Baladi.MunicipalityDesk.Services;

public sealed class CaseHistoryService : ICaseHistoryService
{
    private readonly ICaseHistoryRepository _repository;

    public CaseHistoryService(ICaseHistoryRepository repository) => _repository = repository;

    public async Task RecordAsync(Guid reportId, string eventType, string? previousValue, string? newValue,
        string? actorUserId, string? actorDisplayName, string? description,
        DateTimeOffset occurredAtUtc, CancellationToken cancellationToken = default)
    {
        await _repository.AddAsync(new CaseHistoryEntry
        {
            HistoryId = Guid.NewGuid(),
            ReportId = reportId,
            EventType = eventType,
            PreviousValue = previousValue,
            NewValue = newValue,
            ActorUserId = actorUserId,
            ActorDisplayName = actorDisplayName,
            Description = description,
            OccurredAtUtc = occurredAtUtc
        }, cancellationToken);
    }
}