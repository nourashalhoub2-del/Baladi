using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Messaging;
using Baladi.CitizenPortal.Models;
using Baladi.CitizenPortal.Repositories;
using Baladi.CitizenPortal.ViewModels;
using Baladi.SharedContracts.Enums;
using Baladi.SharedContracts.Messages;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography;

namespace Baladi.CitizenPortal.Services;

public class ReportService : IReportService
{
    private readonly IReportRepository _repository;
    private readonly CitizenDbContext _context;
    private readonly RabbitMqOptions _rabbitMqOptions;
    private readonly ILogger<ReportService> _logger;
    private const int MaxCaseNumberAttempts = 5;
    private readonly IDataProtector _submissionProtector;

    public ReportService(
        IReportRepository repository,
        CitizenDbContext context,
        IOptions<RabbitMqOptions> rabbitMqOptions,
        ILogger<ReportService> logger,
        IDataProtectionProvider protectionProvider)
    {
        _repository = repository;
        _context = context;
        _rabbitMqOptions = rabbitMqOptions.Value;
        _logger = logger;
        _submissionProtector = protectionProvider.CreateProtector("Baladi.ReportSubmission.v1");
    }

    public async Task<CreateReportResult> CreateAsync(
        string citizenUserId, CreateReportViewModel model, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(citizenUserId))
        {
            throw new ValidationException("A signed-in citizen is required to submit a report.");
        }

        // Keep validation effective even if the service is called outside MVC later.
        Validator.ValidateObject(model, new ValidationContext(model), validateAllProperties: true);

        Guid reportId;
        try
        {
            reportId = Guid.Parse(_submissionProtector.Unprotect(model.SubmissionToken));
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            throw new ValidationException("This report form is invalid. Please open a new report form.", exception);
        }

        var existing = await _repository.GetByReportIdForCitizenAsync(reportId, citizenUserId, cancellationToken);
        if (existing is not null)
        {
            return Replay(existing);
        }

        byte[]? photo = null;
        if (model.Photo is not null)
        {
            if (model.Photo.Length <= 0 || model.Photo.Length > Baladi.SharedContracts.ReportPhoto.MaxBytes)
                throw new ValidationException("Photo must be between 1 byte and 512 KB.");
            await using var input = model.Photo.OpenReadStream();
            using var output = new MemoryStream();
            var buffer = new byte[8192];
            int count;
            while ((count = await input.ReadAsync(buffer, cancellationToken)) > 0)
            {
                if (output.Length + count > Baladi.SharedContracts.ReportPhoto.MaxBytes)
                    throw new ValidationException("Photo exceeds 512 KB.");
                output.Write(buffer, 0, count);
            }
            photo = output.ToArray();
        }
        var photoType = Baladi.SharedContracts.ReportPhoto.Validate(photo);

        var report = new Report
        {
            // The protected form token maps to the existing SQL primary key, across retries/restarts.
            ReportId = reportId,
            CitizenUserId = citizenUserId, PhotoContent = photo, PhotoContentType = photoType,
            CaseNumber = string.Empty,
            Category = model.Category,
            SuggestedDepartment = string.IsNullOrWhiteSpace(model.SuggestedDepartment)
                ? null
                : model.SuggestedDepartment.Trim(),
            Description = model.Description.Trim(),
            Location = FormatLocation(model),
            Status = ReportStatus.Submitted,
            Version = 0,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = null
        };

        report.SlaDueAtUtc = report.CreatedAtUtc.AddHours(72);
        await _repository.AddAsync(report, cancellationToken);

        var outbox = new OutboxMessage
        {
            MessageId = Guid.NewGuid(), MessageType = nameof(ReportCreated),
            RoutingKey = _rabbitMqOptions.ReportCreatedRoutingKey, CreatedAtUtc = report.CreatedAtUtc
        };
        _context.OutboxMessages.Add(outbox);

        for (var attempt = 1; attempt <= MaxCaseNumberAttempts; attempt++)
        {
            report.CaseNumber = $"BAL-{report.CreatedAtUtc:yyyy}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";

            outbox.Payload = JsonSerializer.Serialize(new ReportCreated
            {
                MessageId = outbox.MessageId, ReportId = report.ReportId, CaseNumber = report.CaseNumber,
                Category = report.Category, Description = report.Description, Location = report.Location,
                CreatedAtUtc = report.CreatedAtUtc, PhotoContent = report.PhotoContent
            });
            try
            {
                // Same scoped DbContext: EF wraps both INSERTs in one SQL transaction.
                await _repository.SaveChangesAsync(cancellationToken);
                break;
            }
            catch (DbUpdateException exception) when (IsUniqueConstraintViolation(exception))
            {
                // Two requests can pass the lookup together. SQL chooses one winner.
                existing = await _repository.GetByReportIdForCitizenAsync(reportId, citizenUserId, cancellationToken);
                if (existing is not null)
                {
                    _context.ChangeTracker.Clear();
                    return Replay(existing);
                }

                if (attempt == MaxCaseNumberAttempts || !IsCaseNumberCollision(exception))
                {
                    throw;
                }
            }
        }

        _logger.LogInformation("Report {ReportId} and outbox event {MessageId} saved atomically; synchronization pending.",
            report.ReportId, outbox.MessageId);
        return new CreateReportResult(report, outbox.MessageId);
    }

    public Task<List<Report>> GetAllForCitizenAsync(string citizenUserId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(citizenUserId))
        {
            throw new ValidationException("A signed-in citizen is required.");
        }

        return _repository.GetAllForCitizenAsync(citizenUserId, cancellationToken);
    }

    public Task<Report?> GetByReportIdForCitizenAsync(
        Guid reportId, string citizenUserId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(citizenUserId))
        {
            throw new ValidationException("A signed-in citizen is required.");
        }

        return _repository.GetByReportIdForCitizenAsync(reportId, citizenUserId, cancellationToken);
    }

    public async Task<UpdateReportResult> UpdateAsync(string citizenUserId, EditReportViewModel model,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(citizenUserId))
        {
            throw new ValidationException("A signed-in citizen is required.");
        }

        Validator.ValidateObject(model, new ValidationContext(model), validateAllProperties: true);

        var existing = await _repository.GetByReportIdForCitizenAsync(model.ReportId, citizenUserId, cancellationToken)
            ?? throw new KeyNotFoundException("Report not found.");
        if (!ReportCitizenRules.CanEdit(existing.Status))
        {
            throw new ValidationException("This report can no longer be edited.");
        }

        if (existing.Version != model.ExpectedVersion)
        {
            throw new DbUpdateConcurrencyException(
                "This report was updated elsewhere. Reload the page and try again.");
        }

        var category = model.Category;
        var description = model.Description.Trim();
        var location = model.Location.Trim();
        if (!CaseServiceAllowedCategories.Contains(category))
        {
            throw new ValidationException("Please select a category from the available options.");
        }

        var updatedAtUtc = DateTimeOffset.UtcNow;
        var newVersion = model.ExpectedVersion + 1;

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var message = new ReportDetailsChanged
        {
            MessageId = Guid.NewGuid(),
            ReportId = existing.ReportId,
            CaseNumber = existing.CaseNumber,
            Category = category,
            Description = description,
            Location = location,
            Version = newVersion,
            UpdatedAtUtc = updatedAtUtc
        };

        _context.OutboxMessages.Add(new OutboxMessage
        {
            MessageId = message.MessageId,
            MessageType = nameof(ReportDetailsChanged),
            RoutingKey = _rabbitMqOptions.ReportDetailsChangedRoutingKey,
            Payload = JsonSerializer.Serialize(message),
            CreatedAtUtc = updatedAtUtc
        });
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        _logger.LogInformation("Report {ReportId} edit requested against next version {Version}; outbox {MessageId} pending.",
            existing.ReportId, newVersion, message.MessageId);
        return new UpdateReportResult { Report = existing, MessageId = message.MessageId };
    }

    public async Task<CancelReportResult> CancelAsync(string citizenUserId, Guid reportId, long expectedVersion,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(citizenUserId))
        {
            throw new ValidationException("A signed-in citizen is required.");
        }

        var existing = await _repository.GetByReportIdForCitizenAsync(reportId, citizenUserId, cancellationToken)
            ?? throw new KeyNotFoundException("Report not found.");
        if (!ReportCitizenRules.CanCancel(existing.Status))
        {
            throw new ValidationException("This report can no longer be canceled.");
        }

        if (existing.Version != expectedVersion)
        {
            throw new DbUpdateConcurrencyException(
                "This report was updated elsewhere. Reload the page and try again.");
        }

        var updatedAtUtc = DateTimeOffset.UtcNow;
        var newVersion = expectedVersion + 1;

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var message = new ReportCancelled
        {
            MessageId = Guid.NewGuid(),
            ReportId = existing.ReportId,
            CaseNumber = existing.CaseNumber,
            Version = newVersion,
            UpdatedAtUtc = updatedAtUtc
        };

        _context.OutboxMessages.Add(new OutboxMessage
        {
            MessageId = message.MessageId,
            MessageType = nameof(ReportCancelled),
            RoutingKey = _rabbitMqOptions.ReportCancelledRoutingKey,
            Payload = JsonSerializer.Serialize(message),
            CreatedAtUtc = updatedAtUtc
        });
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        _logger.LogInformation("Report {ReportId} cancellation requested against next version {Version}; outbox {MessageId} pending.",
            reportId, newVersion, message.MessageId);
        return new CancelReportResult { Report = existing, MessageId = message.MessageId };
    }

    private static readonly HashSet<string> CaseServiceAllowedCategories = new(StringComparer.Ordinal)
    {
        "Pothole", "Noise Complaint", "Missed Garbage Collection",
        "Broken Streetlight", "Water Leak", "Other"
    };

    private static bool IsCaseNumberCollision(DbUpdateException exception)
    {
        return exception.InnerException is SqlException sqlException
            && sqlException.Errors.Cast<SqlError>().Any(error =>
                (error.Number == 2601 || error.Number == 2627)
                && error.Message.Contains("IX_Reports_CaseNumber", StringComparison.Ordinal));
    }

    private CreateReportResult Replay(Report report)
    {
        _logger.LogInformation("Repeated form submission returned existing report {ReportId}, case {CaseNumber}; no new event created.",
            report.ReportId, report.CaseNumber);
        // Replays never create another outbox event.
        return new CreateReportResult(report, Guid.Empty, IsReplay: true);
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException sqlException
        && sqlException.Errors.Cast<SqlError>().Any(error => error.Number is 2601 or 2627);

    private static string FormatLocation(CreateReportViewModel model)
    {
        var location = model.Location.Trim();
        if (model.Latitude is null || model.Longitude is null)
        {
            return location;
        }

        var coordinates = string.Format(CultureInfo.InvariantCulture, "({0:0.00000}, {1:0.00000})",
            model.Latitude.Value, model.Longitude.Value);
        return location.Contains(coordinates, StringComparison.Ordinal) ? location : location + " " + coordinates;
    }
}
