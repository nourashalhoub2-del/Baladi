using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Baladi.CitizenPortal.Configuration;
using Baladi.CitizenPortal.ViewModels;
using Baladi.SharedContracts;
using Microsoft.Extensions.Options;

namespace Baladi.CitizenPortal.Services;

public sealed class ComplaintClassificationService : IComplaintClassificationService
{
    private static readonly Regex WordRegex = new(@"\b[\w']+\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly AiClassificationOptions _options;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<ComplaintClassificationService> _logger;

    public ComplaintClassificationService(
        IOptions<AiClassificationOptions> options,
        IHttpClientFactory httpClientFactory,
        ILogger<ComplaintClassificationService> logger)
    {
        _options = options.Value;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task<ComplaintClassificationResult> ClassifyAsync(string description, string? currentCategory,
        CancellationToken cancellationToken = default)
    {
        var trimmed = description?.Trim() ?? string.Empty;
        if (trimmed.Length < 10)
        {
            return RuleBased(trimmed, currentCategory, "Add more detail for a better suggestion.");
        }

        if (_options.IsConfigured)
        {
            try
            {
                var fromAi = await TryAiAsync(trimmed, currentCategory, cancellationToken);
                if (fromAi is not null)
                {
                    return fromAi;
                }
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
            {
                _logger.LogWarning(exception, "AI classification unavailable; using rule-based fallback.");
            }
        }

        return RuleBased(trimmed, currentCategory,
            _options.IsConfigured ? null : "AI is not configured locally; using keyword suggestions.");
    }

    private ComplaintClassificationResult RuleBased(string description, string? currentCategory, string? note)
    {
        var text = description.ToLowerInvariant();
        var category = currentCategory;
        if (string.IsNullOrWhiteSpace(category) || !CreateReportViewModel.Categories.Contains(category))
        {
            category = text switch
            {
                _ when ContainsAny(text, "garbage", "trash", "waste", "dumpster") => "Missed Garbage Collection",
                _ when ContainsAny(text, "light", "streetlight", "lamp") => "Broken Streetlight",
                _ when ContainsAny(text, "water", "leak", "pipe", "flood") => "Water Leak",
                _ when ContainsAny(text, "noise", "loud", "music", "construction") => "Noise Complaint",
                _ when ContainsAny(text, "pothole", "road", "street", "asphalt") => "Pothole",
                _ => "Other"
            };
        }

        var department = DepartmentCatalog.ResolveDepartment(category);
        var summary = TruncateSummary(description);
        return new ComplaintClassificationResult
        {
            SuggestedCategory = category,
            SuggestedDepartment = department,
            Summary = summary,
            UsedAi = false,
            ConfidenceNote = note
        };
    }

    private async Task<ComplaintClassificationResult?> TryAiAsync(string description, string? currentCategory,
        CancellationToken cancellationToken)
    {
        var categories = string.Join(", ", CreateReportViewModel.Categories);
        var departments = string.Join(", ", DepartmentCatalog.Departments);
        var prompt = $$"""
            You assist a municipal complaint portal. Analyze the complaint and respond ONLY with minified JSON:
            {"category":"one of: {{categories}}","department":"one of: {{departments}}","summary":"max 120 chars"}
            Current category hint: {{currentCategory ?? "none"}}
            Complaint: {{description}}
            """;

        var client = _httpClientFactory.CreateClient(nameof(ComplaintClassificationService));
        client.Timeout = TimeSpan.FromSeconds(_options.TimeoutSeconds);
        using var request = new HttpRequestMessage(HttpMethod.Post, _options.Endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);
        request.Content = new StringContent(JsonSerializer.Serialize(new
        {
            model = _options.Model,
            temperature = 0.2,
            messages = new[]
            {
                new { role = "system", content = "Return valid JSON only. Do not include personal data in summary." },
                new { role = "user", content = prompt }
            }
        }), Encoding.UTF8, "application/json");

        using var response = await client.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var content = document.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content")
            .GetString();
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        using var suggestion = JsonDocument.Parse(content);
        var root = suggestion.RootElement;
        var category = root.GetProperty("category").GetString() ?? "Other";
        var department = root.GetProperty("department").GetString() ?? DepartmentCatalog.ResolveDepartment(category);
        if (!CreateReportViewModel.Categories.Contains(category))
        {
            category = "Other";
        }

        if (!DepartmentCatalog.Departments.Contains(department))
        {
            department = DepartmentCatalog.ResolveDepartment(category);
        }

        var summary = root.TryGetProperty("summary", out var summaryElement)
            ? summaryElement.GetString() ?? TruncateSummary(description)
            : TruncateSummary(description);

        return new ComplaintClassificationResult
        {
            SuggestedCategory = category,
            SuggestedDepartment = department,
            Summary = TruncateSummary(summary),
            UsedAi = true,
            ConfidenceNote = "AI suggestion — please review before submitting."
        };
    }

    private static bool ContainsAny(string text, params string[] words) =>
        words.Any(word => text.Contains(word, StringComparison.Ordinal));

    private static string TruncateSummary(string value)
    {
        var normalized = value.Trim();
        if (normalized.Length <= 120)
        {
            return normalized;
        }

        return normalized[..117] + "...";
    }
}