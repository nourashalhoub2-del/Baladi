using Baladi.MunicipalityDesk.Models;

namespace Baladi.MunicipalityDesk.ViewModels;

public sealed class CaseDetailsViewModel
{
    public required MunicipalCase Case { get; init; }

    public IReadOnlyList<CaseNote> Notes { get; init; } = [];

    public IReadOnlyList<CaseHistoryEntry> History { get; init; } = [];

    public AddCaseNoteViewModel NoteForm { get; init; } = new();
}