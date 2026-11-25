using Baladi.SharedContracts.Permits;
namespace Baladi.MunicipalityDesk.Models;
public sealed class PermitReview
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RequestId { get; set; }
    public long Version { get; set; }
    public PermitStatus Status { get; set; }
    public string ActorId { get; set; } = "";
    public string Note { get; set; } = "";
    public DateTimeOffset OccurredAtUtc { get; set; }
}
