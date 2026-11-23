using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.ViewModels;

namespace Baladi.MunicipalityDesk.Services;

public interface ICaseNoteService
{
    Task<CaseNote> AddAsync(string staffUserId, string staffDisplayName, AddCaseNoteViewModel model,
        CancellationToken cancellationToken = default);
    Task<List<CaseNote>> GetForReportAsync(Guid reportId, CancellationToken cancellationToken = default);
}