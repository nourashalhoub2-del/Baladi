using System.ComponentModel.DataAnnotations;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Repositories;
using Baladi.MunicipalityDesk.ViewModels;

namespace Baladi.MunicipalityDesk.Services;

public sealed class CaseNoteService : ICaseNoteService
{
    private readonly ICaseNoteRepository _notes;
    private readonly ICaseRepository _cases;
    private readonly ICaseHistoryService _history;
    private readonly MunicipalityDbContext _context;
    private readonly ILogger<CaseNoteService> _logger;

    public CaseNoteService(
        ICaseNoteRepository notes,
        ICaseRepository cases,
        ICaseHistoryService history,
        MunicipalityDbContext context,
        ILogger<CaseNoteService> logger)
    {
        _notes = notes;
        _cases = cases;
        _history = history;
        _context = context;
        _logger = logger;
    }

    public Task<List<CaseNote>> GetForReportAsync(Guid reportId, CancellationToken cancellationToken = default)
    {
        return _notes.GetForReportAsync(reportId, cancellationToken);
    }

    public async Task<CaseNote> AddAsync(string staffUserId, string staffDisplayName, AddCaseNoteViewModel model,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(staffUserId))
        {
            throw new ValidationException("A signed-in staff member is required to add notes.");
        }

        Validator.ValidateObject(model, new ValidationContext(model), validateAllProperties: true);

        if (model.ReportId == Guid.Empty)
        {
            throw new ValidationException("The case is invalid.");
        }

        _ = await _cases.GetByReportIdAsync(model.ReportId, cancellationToken)
            ?? throw new KeyNotFoundException("This municipal case no longer exists.");

        var timestamp = DateTimeOffset.UtcNow;
        var note = new CaseNote
        {
            NoteId = Guid.NewGuid(),
            ReportId = model.ReportId,
            Content = model.Content.Trim(),
            StaffUserId = staffUserId,
            StaffDisplayName = staffDisplayName.Trim(),
            CreatedAtUtc = timestamp
        };

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await _notes.AddAsync(note, cancellationToken);
        await _history.RecordAsync(model.ReportId, CaseHistoryEventTypes.NoteAdded, null, null,
            staffUserId, staffDisplayName, "Internal note added", timestamp, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        _logger.LogInformation("Staff {StaffUserId} added note {NoteId} to case {ReportId}.", staffUserId, note.NoteId,
            model.ReportId);
        return note;
    }
}