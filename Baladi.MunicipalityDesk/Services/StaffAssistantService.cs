using System.Collections.Concurrent;
using System.Text.Json;
using Baladi.MunicipalityDesk.Configuration;
using Baladi.MunicipalityDesk.Data;
using Baladi.SharedContracts.Ai;
using Baladi.SharedContracts.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Baladi.MunicipalityDesk.Services;

public interface IStaffAssistant
{
    Task<(string Text, bool UsedExternalAi)> ReplyAsync(string userId, bool privileged, string question, CancellationToken cancellationToken);
}

public sealed class StaffAssistantService : IStaffAssistant
{
    private static readonly ConcurrentDictionary<string, Queue<DateTimeOffset>> Rates = new();
    private readonly MunicipalityDbContext _db;
    private readonly AiClassificationOptions _options;
    private readonly IHttpClientFactory _http;
    private readonly ILogger<StaffAssistantService> _logger;

    public StaffAssistantService(MunicipalityDbContext db, IOptions<AiClassificationOptions> options,
        IHttpClientFactory http, ILogger<StaffAssistantService> logger)
    {
        _db = db;
        _options = options.Value;
        _http = http;
        _logger = logger;
    }

    public async Task<(string Text, bool UsedExternalAi)> ReplyAsync(string userId, bool privileged, string question, CancellationToken cancellationToken)
    {
        if (!Allow(userId))
        {
            return ("Too many questions. Wait a minute and try again. This is not an AI answer.", false);
        }

        var history = await _db.AssistantTurns.AsNoTracking()
            .Where(item => item.UserId == userId && (item.Role == "user" || item.Role == "assistant"))
            .OrderByDescending(item => item.CreatedAtUtc).Take(8).ToListAsync(cancellationToken);
        history.Reverse();

        if (!_options.IsConfigured)
        {
            return (await FallbackAsync("The external AI service is not configured. This is a local summary, not an AI answer.", cancellationToken), false);
        }

        var tools = new List<AiTool>
        {
            new("complaint_counts", "Count complaints by status. No citizen names.", """{"type":"object","properties":{},"additionalProperties":false}"""),
            new("oldest_open_complaints", "List the oldest open complaints by case number, category, and status. Include a citizen name only when privileged is already enforced by the server.", """{"type":"object","properties":{},"additionalProperties":false}"""),
            new("today_appointments", "List today's appointments with reference, service, and status.", """{"type":"object","properties":{},"additionalProperties":false}"""),
            new("payment_summary", "Count sandbox payments by status and sum paid amounts. No card data.", """{"type":"object","properties":{},"additionalProperties":false}"""),
            new("pending_applications", "List service applications that are not completed.", """{"type":"object","properties":{},"additionalProperties":false}""")
        };

        var prompt = privileged
            ? "You assist an authorized Baladi municipal manager. Use tools for figures. Never invent counts. Do not include payment card data. Answer in the language of the question."
            : "You assist a Baladi municipal staff member. Use tools for figures. Never invent counts. Do not reveal citizen names, national identifiers, or payment account details. Answer in the language of the question.";

        var outcome = await MunicipalAiChat.CompleteAsync(
            _http.CreateClient("baladi-ai"),
            new AiChatSettings { Endpoint = _options.Endpoint, ApiKey = _options.ApiKey!, Model = _options.Model, TimeoutSeconds = _options.TimeoutSeconds },
            prompt, history.Select(item => (item.Role, item.Text)).ToList(), question, tools,
            (name, _, token) => ExecuteAsync(name, privileged, token), cancellationToken);

        if (outcome.UsedExternalAi) return (outcome.Text, true);
        _logger.LogWarning("Staff assistant used the local fallback because the external AI call failed ({Failure}, status {StatusCode}). {ProviderMessage}", outcome.Failure, outcome.StatusCode, outcome.ProviderMessage);
        return (await FallbackAsync("The external AI service did not answer. This is a local summary, not an AI answer.", cancellationToken), false);
    }

    private async Task<string> ExecuteAsync(string name, bool privileged, CancellationToken cancellationToken)
    {
        switch (name)
        {
            case "complaint_counts":
                var cases = await _db.Cases.AsNoTracking().GroupBy(item => item.Status).Select(group => new { Status = group.Key.ToString(), Count = group.Count() }).ToListAsync(cancellationToken);
                return JsonSerializer.Serialize(cases);
            case "oldest_open_complaints":
                var open = await _db.Cases.AsNoTracking()
                    .Where(item => item.Status != ReportStatus.Resolved && item.Status != ReportStatus.Closed && item.Status != ReportStatus.Cancelled && item.Status != ReportStatus.Rejected)
                    .OrderBy(item => item.CreatedAtUtc).Take(8)
                    .Select(item => new { item.CaseNumber, item.Category, Status = item.Status.ToString(), item.CreatedAtUtc }).ToListAsync(cancellationToken);
                return JsonSerializer.Serialize(new { includeCitizenNames = false, privileged, cases = open });
            case "today_appointments":
                var local = Baladi.SharedContracts.LebanonTime.ToLocal(DateTimeOffset.UtcNow).Date;
                var start = Baladi.SharedContracts.LebanonTime.ToUtc(DateOnly.FromDateTime(local), TimeOnly.MinValue);
                var rows = await _db.Appointments.AsNoTracking().Where(item => item.StartsAtUtc >= start && item.StartsAtUtc < start.AddDays(1))
                    .Select(item => new { item.Reference, item.ServiceName, item.Status, item.StartsAtUtc, Name = privileged ? item.CitizenName : null }).ToListAsync(cancellationToken);
                return JsonSerializer.Serialize(rows);
            case "payment_summary":
                var payments = await _db.Payments.AsNoTracking().GroupBy(item => item.Status).Select(group => new { group.Key, Count = group.Count(), Amount = group.Sum(item => item.Amount) }).ToListAsync(cancellationToken);
                return JsonSerializer.Serialize(payments);
            case "pending_applications":
                var apps = await _db.Applications.AsNoTracking().Where(item => item.Status == "Submitted" || item.Status == "UnderReview")
                    .Select(item => new { item.Reference, item.ServiceName, item.Status }).ToListAsync(cancellationToken);
                return JsonSerializer.Serialize(apps);
            default:
                return "{\"error\":\"Unknown tool.\"}";
        }
    }

    private async Task<string> FallbackAsync(string lead, CancellationToken cancellationToken)
    {
        var pending = await _db.Cases.CountAsync(item => item.Status == ReportStatus.Submitted || item.Status == ReportStatus.UnderReview, cancellationToken);
        var paid = await _db.Payments.CountAsync(item => item.Status == "Paid", cancellationToken);
        return $"{lead} Complaints awaiting first review: {pending}. Sandbox payments marked paid: {paid}.";
    }

    private static bool Allow(string userId)
    {
        var now = DateTimeOffset.UtcNow;
        var queue = Rates.GetOrAdd(userId, _ => new Queue<DateTimeOffset>());
        lock (queue)
        {
            while (queue.Count > 0 && queue.Peek() < now.AddMinutes(-1)) queue.Dequeue();
            if (queue.Count >= 20) return false;
            queue.Enqueue(now);
            return true;
        }
    }
}