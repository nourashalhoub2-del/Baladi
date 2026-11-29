using System.Text.Json;
using Baladi.SharedContracts.Ai;

namespace Baladi.Tests;

public sealed class GeminiLiveTests
{
    [Fact]
    public async Task Gemini_chat_completion_returns_text()
    {
        var secretsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Microsoft", "UserSecrets", "baladi-citizenportal-development", "secrets.json");
        if (!File.Exists(secretsPath))
        {
            throw new InvalidOperationException("Gemini credentials were not available, so this test did not run.");
        }

        using var secrets = JsonDocument.Parse(await File.ReadAllTextAsync(secretsPath));
        var apiKey = secrets.RootElement.GetProperty("AiClassification:ApiKey").GetString();
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException("Gemini credentials were not available, so this test did not run.");
        }

        using var client = new HttpClient();
        var outcome = await MunicipalAiChat.CompleteAsync(
            client,
            new AiChatSettings
            {
                Endpoint = "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions",
                ApiKey = apiKey,
                Model = "gemini-3.5-flash-lite",
                TimeoutSeconds = 30
            },
            "Reply with one short sentence.",
            Array.Empty<(string Role, string Text)>(),
            "Say ready if you can answer.",
            Array.Empty<AiTool>(),
            (_, _, _) => Task.FromResult("{}"),
            CancellationToken.None);

        Assert.True(outcome.UsedExternalAi, $"{outcome.Failure} {outcome.StatusCode} {outcome.ProviderMessage}");
        Assert.False(string.IsNullOrWhiteSpace(outcome.Text));
    }
}
