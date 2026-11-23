namespace Baladi.SharedContracts.Messages;

/// <summary>
/// Sent by CitizenPortal after a citizen updates an eligible report's content.
/// </summary>
public sealed class ReportDetailsChanged
{
    public required Guid MessageId { get; init; }
    public required Guid ReportId { get; init; }
    public required string CaseNumber { get; init; }
    public required string Category { get; init; }
    public required string Description { get; init; }
    public required string Location { get; init; }
    public required long Version { get; init; }
    public required DateTimeOffset UpdatedAtUtc { get; init; }
}