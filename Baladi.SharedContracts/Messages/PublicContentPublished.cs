namespace Baladi.SharedContracts.Messages;

/// <summary>
/// Published by Municipality Desk when a public service or announcement changes.
/// Citizen Portal stores the same content for residents.
/// </summary>
public sealed class PublicContentPublished
{
    public required Guid MessageId { get; init; }

    /// <summary>Same value as ContentId. The existing publisher stores it as the correlation id.</summary>
    public required Guid ReportId { get; init; }

    public required Guid ContentId { get; init; }
    public required string ContentKind { get; init; }
    public required long Version { get; init; }
    public required string Payload { get; init; }
    public required DateTimeOffset UpdatedAtUtc { get; init; }
}