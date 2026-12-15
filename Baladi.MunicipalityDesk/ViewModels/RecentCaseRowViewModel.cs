using Baladi.SharedContracts.Enums;

namespace Baladi.MunicipalityDesk.ViewModels;

public sealed class RecentCaseRowViewModel
{
    public Guid ReportId { get; init; }
    public required string CaseNumber { get; init; }
    public required string Category { get; init; }
    public required string Location { get; init; }
    public required string Priority { get; init; }
    public ReportStatus Status { get; init; }
    public required string Department { get; init; }
    public DateTimeOffset CreatedAtUtc { get; init; }
}