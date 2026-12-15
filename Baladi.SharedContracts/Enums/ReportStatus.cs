namespace Baladi.SharedContracts.Enums;

/// <summary>
/// Status values understood by both applications.
/// </summary>
public enum ReportStatus
{
    Submitted = 0,
    UnderReview = 1,
    Assigned = 2,
    InProgress = 3,
    Resolved = 4,
    Closed = 5,
    Rejected = 6,
    Cancelled = 7
}
