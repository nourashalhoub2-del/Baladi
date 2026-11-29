namespace Baladi.CitizenPortal.Configuration;

public sealed class AiClassificationOptions
{
    public const string SectionName = "AiClassification";

    public string? ApiKey { get; set; }

    public string Endpoint { get; set; } = "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions";

    public string Model { get; set; } = "gemini-3.5-flash-lite";

    public int TimeoutSeconds { get; set; } = 20;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
}