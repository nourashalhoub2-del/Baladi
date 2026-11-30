using Baladi.SharedContracts.Permits;
namespace Baladi.MunicipalityDesk.Models;
public sealed class PermitSubmission
{
    public Guid Id { get; set; }
    public Guid RequestId { get; set; }
    public string Note { get; set; } = "";
    public SubmissionOutcome Outcome { get; set; }
    public string? OutcomeReason { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}
