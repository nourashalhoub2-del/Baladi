using System.Text.Json;
using System.Text.RegularExpressions;
using Baladi.CitizenPortal.Configuration;
using Baladi.CitizenPortal.ViewModels;
using Baladi.SharedContracts;
using Baladi.SharedContracts.Ai;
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
            var fromAi = await TryAiAsync(trimmed, currentCategory, cancellationToken);
            if (fromAi is not null)
            {
                return fromAi;
            }

            return RuleBased(trimmed, currentCategory,
                "The AI provider did not answer. This is a keyword suggestion, not an AI answer.");
        }

        return RuleBased(trimmed, currentCategory, "AI is not configured locally; using keyword suggestions.");
    }

    private ComplaintClassificationResult RuleBased(string description, string? currentCategory, string? note)
    {
        var text = description.ToLowerInvariant();
        var category = currentCategory;
        if (string.IsNullOrWhiteSpace(category) || !CreateReportViewModel.Categories.Contains(category))
        {
            category = text switch
            {
                _ when ContainsAny(text, "garbage", "trash", "waste", "dumpster", "قمامة", "نفايات", "ordures", "poubelle", "déchets") => "Missed Garbage Collection",
                _ when ContainsAny(text, "light", "streetlight", "lamp", "إنارة", "مصباح", "éclairage", "lampe", "réverbère") => "Broken Streetlight",
                _ when ContainsAny(text, "water", "leak", "pipe", "flood", "تسرب", "مياه", "أنبوب", "فيضان", "fuite", "eau", "tuyau", "inondation") => "Water Leak",
                _ when ContainsAny(text, "noise", "loud", "music", "construction", "ضجيج", "ضوضاء", "bruit", "musique") => "Noise Complaint",
                _ when ContainsAny(text, "pothole", "asphalt", "حفرة", "nid-de-poule", "chaussée") => "Pothole",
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
        var outcome = await MunicipalAiChat.CompleteAsync(
            client,
            new AiChatSettings
            {
                Endpoint = _options.Endpoint,
                ApiKey = _options.ApiKey!,
                Model = _options.Model,
                TimeoutSeconds = _options.TimeoutSeconds
            },
            "Return valid JSON only. Do not include personal data in summary.",
            Array.Empty<(string Role, string Text)>(),
            prompt,
            Array.Empty<AiTool>(),
            (_, _, _) => Task.FromResult("{}"),
            cancellationToken);
        if (!outcome.UsedExternalAi)
        {
            _logger.LogWarning(
                "AI classification was not answered ({Failure}, status {StatusCode}). {ProviderMessage}",
                outcome.Failure, outcome.StatusCode, outcome.ProviderMessage);
            return null;
        }

        JsonDocument suggestion;
        try
        {
            suggestion = JsonDocument.Parse(ExtractJson(outcome.Text));
        }
        catch (JsonException)
        {
            _logger.LogWarning("AI classification returned text that was not JSON. The keyword suggestion is not an AI answer.");
            return null;
        }

        using (suggestion)
        {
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
    }

    private static string ExtractJson(string content)
    {
        var start = content.IndexOf('{');
        var end = content.LastIndexOf('}');
        return start >= 0 && end > start ? content[start..(end + 1)] : content;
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