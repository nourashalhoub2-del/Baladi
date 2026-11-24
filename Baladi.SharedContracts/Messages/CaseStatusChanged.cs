using Baladi.SharedContracts.Enums;

namespace Baladi.SharedContracts.Messages;

/// <summary>
/// Authoritative municipal snapshot after a status change or citizen request decision.
/// </summary>
public sealed class CaseStatusChanged
{
    public required Guid MessageId { get; init; }
    public required Guid ReportId { get; init; }
    public required string CaseNumber { get; init; }
    public required ReportStatus Status { get; init; }

    public string? Category { get; init; }
    public string? Description { get; init; }
    public string? Location { get; init; }

    // Starts at 1 for the first municipal decision and increases for each decision.
    // Lets CitizenPortal ignore an older update delivered after a newer one.
    public required long Version { get; init; }

    public required DateTimeOffset UpdatedAtUtc { get; init; }
}
