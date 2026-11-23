using Baladi.MunicipalityDesk.Models;
using Baladi.SharedContracts.Messages;
using Baladi.SharedContracts.Enums;

namespace Baladi.MunicipalityDesk.Services;

public interface ICaseService
{
    IReadOnlyList<ReportStatus> GetAllowedNextStatuses(ReportStatus status);
    Task<UpdateCaseStatusResult> UpdateStatusAsync(Guid reportId, ReportStatus newStatus,
        long expectedVersion, CancellationToken cancellationToken = default);
    // True means a case was inserted; false means an identical report already exists.
    Task<bool> CreateFromReportAsync(ReportCreated message, CancellationToken cancellationToken = default);
    Task<List<MunicipalCase>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<MunicipalCase?> GetByReportIdAsync(Guid reportId, CancellationToken cancellationToken = default);
    Task<string> ApplyReportDetailsChangedAsync(ReportDetailsChanged message,
        CancellationToken cancellationToken = default);
    Task<string> ApplyReportCancelledAsync(ReportCancelled message,
        CancellationToken cancellationToken = default);
}
