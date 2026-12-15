using Baladi.SharedContracts.Enums;

namespace Baladi.MunicipalityDesk.Models;

public class MunicipalCase
{
    public CasePriority Priority { get; set; } = CasePriority.Normal;
    public string? DepartmentName { get; set; }
    public string? AssignedStaffName { get; set; }
    public string? CrewName { get; set; }
    public DateTimeOffset? ScheduledForUtc { get; set; }
    public DateTimeOffset? SlaDueAtUtc { get; set; }
    public DateTimeOffset? ResolvedAtUtc { get; set; }
    public byte[]? PhotoContent { get; set; }
    public string? PhotoContentType { get; set; }

    public Guid? DepartmentId { get; set; }
    public Guid? CrewId { get; set; }
    public string? AssignedStaffId { get; set; }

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
