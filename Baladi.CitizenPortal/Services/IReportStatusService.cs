using Baladi.SharedContracts.Messages;

namespace Baladi.CitizenPortal.Services;

public interface IReportStatusService
{
    Task<StatusProcessingResult> ProcessAsync(CaseStatusChanged message, CancellationToken cancellationToken = default);
    // True means applied; false means a valid duplicate or outdated event was safely ignored.
    Task<bool> ApplyAsync(CaseStatusChanged message, CancellationToken cancellationToken = default);
}
