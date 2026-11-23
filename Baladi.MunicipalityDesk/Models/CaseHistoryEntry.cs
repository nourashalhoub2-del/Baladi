namespace Baladi.MunicipalityDesk.Models;

public sealed class CaseHistoryEntry
{
    public Guid HistoryId { get; set; }

    public Guid ReportId { get; set; }

    public MunicipalCase? Case { get; set; }

    public required string EventType { get; set; }

    public string? PreviousValue { get; set; }

    public string? NewValue { get; set; }

    public string? ActorUserId { get; set; }

    public string? ActorDisplayName { get; set; }

    public string? Description { get; set; }

    public DateTimeOffset OccurredAtUtc { get; set; }
}