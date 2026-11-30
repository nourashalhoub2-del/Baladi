using Baladi.SharedContracts.Enums;

namespace Baladi.CitizenPortal.Models;

public class Report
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

    public Guid ReportId { get; set; }

    /// <summary>
    /// Owner of this report. Legacy rows may be null until backfilled; new reports always set this server-side.
    /// </summary>
    public string? CitizenUserId { get; set; }

    public CitizenUser? CitizenUser { get; set; }
    public required string CaseNumber { get; set; }
    public required string Category { get; set; }

    public string? SuggestedDepartment { get; set; }
    public required string Description { get; set; }
    public required string Location { get; set; }
    public ReportStatus Status { get; set; } = ReportStatus.Submitted;
    public long Version { get; set; } = 0;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? UpdatedAtUtc { get; set; }
}
