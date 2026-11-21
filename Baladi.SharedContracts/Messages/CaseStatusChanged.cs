using Baladi.SharedContracts.Enums;

namespace Baladi.SharedContracts.Messages;

/// <summary>
/// Sent by MunicipalityDesk after a case status change has been saved.
/// </summary>
public sealed class CaseStatusChanged
{
    public required Guid MessageId { get; init; }
    public required Guid ReportId { get; init; }
    public required string CaseNumber { get; init; }
    public required ReportStatus Status { get; init; }

    // Starts at 1 for the first status change and increases for each change.
    // Lets CitizenPortal ignore an older update delivered after a newer one.
    public required long Version { get; init; }

    public required DateTimeOffset UpdatedAtUtc { get; init; }
}
