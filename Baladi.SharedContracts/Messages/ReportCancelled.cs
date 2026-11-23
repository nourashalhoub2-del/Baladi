namespace Baladi.SharedContracts.Messages;

/// <summary>
/// Sent by CitizenPortal when a citizen cancels an eligible report.
/// </summary>
public sealed class ReportCancelled
{
    public required Guid MessageId { get; init; }
    public required Guid ReportId { get; init; }
    public required string CaseNumber { get; init; }
    public required long Version { get; init; }
    public required DateTimeOffset UpdatedAtUtc { get; init; }
}