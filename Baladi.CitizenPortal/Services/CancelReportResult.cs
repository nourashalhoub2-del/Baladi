using Baladi.CitizenPortal.Models;

namespace Baladi.CitizenPortal.Services;

public sealed class CancelReportResult
{
    public required Report Report { get; init; }
    public Guid MessageId { get; init; }
}