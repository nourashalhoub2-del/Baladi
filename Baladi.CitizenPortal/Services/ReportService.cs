using System.ComponentModel.DataAnnotations;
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

        var report = new Report
        {
            // The protected form token maps to the existing SQL primary key, across retries/restarts.
            ReportId = reportId,
            CitizenUserId = citizenUserId,
            CaseNumber = string.Empty,
            Category = model.Category,
            Description = model.Description.Trim(),
            Location = model.Location.Trim(),
            Status = ReportStatus.Submitted,
            Version = 0,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = null
        };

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
                CreatedAtUtc = report.CreatedAtUtc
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
}
