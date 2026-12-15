namespace Baladi.MunicipalityDesk.Services;

public interface ICaseHistoryService
{
    Task RecordAsync(Guid reportId, string eventType, string? previousValue, string? newValue,
        string? actorUserId, string? actorDisplayName, string? description,
        DateTimeOffset occurredAtUtc, CancellationToken cancellationToken = default);
}