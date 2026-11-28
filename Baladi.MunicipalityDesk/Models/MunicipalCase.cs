using Baladi.SharedContracts.Enums;

namespace Baladi.MunicipalityDesk.Models;

public class MunicipalCase
{
    public Guid ReportId { get; set; }
    public required string CaseNumber { get; set; }
    public required string Category { get; set; }

    public required string Department { get; set; }
    public required string Description { get; set; }
    public required string Location { get; set; }
    public ReportStatus Status { get; set; } = ReportStatus.Submitted;
    public long Version { get; set; } = 0;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? UpdatedAtUtc { get; set; }
}
