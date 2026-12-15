namespace Baladi.SharedContracts.Messages;

/// <summary>
/// Request sent by CitizenPortal to change confirmed report content. MunicipalityDesk decides eligibility.
/// </summary>
public sealed class ReportDetailsChanged
{
    public required Guid MessageId { get; init; }
    public required Guid ReportId { get; init; }
    public required string CaseNumber { get; init; }
    public required string Category { get; init; }
    public required string Description { get; init; }
    public required string Location { get; init; }
    // Requested next version: municipality accepts only when its current version equals Version - 1.
    public required long Version { get; init; }
    public required DateTimeOffset UpdatedAtUtc { get; init; }
}