namespace Baladi.SharedContracts.Messages;

/// <summary>
/// Request sent by CitizenPortal to cancel a report. MunicipalityDesk confirms or rejects it.
/// </summary>
public sealed class ReportCancelled
{
    public required Guid MessageId { get; init; }
    public required Guid ReportId { get; init; }
    public required string CaseNumber { get; init; }
    // Requested next version: municipality accepts only when its current version equals Version - 1.
    public required long Version { get; init; }
    public required DateTimeOffset UpdatedAtUtc { get; init; }
}