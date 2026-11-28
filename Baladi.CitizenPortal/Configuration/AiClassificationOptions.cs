namespace Baladi.CitizenPortal.Configuration;

public sealed class AiClassificationOptions
{
    public const string SectionName = "AiClassification";

    public string? ApiKey { get; set; }

    public string Endpoint { get; set; } = "https://api.openai.com/v1/chat/completions";

    public string Model { get; set; } = "gpt-4o-mini";

    public int TimeoutSeconds { get; set; } = 20;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
}