namespace Baladi.SharedContracts.Messages;

/// <summary>
/// Sent by CitizenPortal after a citizen report has been saved.
/// </summary>
public sealed class ReportCreated
{
    // Identifies this event so a consumer can detect repeated delivery.
    public byte[]? PhotoContent { get; init; }

    public required Guid MessageId { get; init; }

    // Identifies the same report in both applications.
    public required Guid ReportId { get; init; }

    public required string CaseNumber { get; init; }
    public required string Category { get; init; }
    public required string Description { get; init; }
    public required string Location { get; init; }
    public required DateTimeOffset CreatedAtUtc { get; init; }
}
