namespace Baladi.MunicipalityDesk.Models;

public sealed class CaseNote
{
    public Guid NoteId { get; set; }

    public Guid ReportId { get; set; }

    public MunicipalCase? Case { get; set; }

    public required string Content { get; set; }

    public required string StaffUserId { get; set; }

    public required string StaffDisplayName { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
}