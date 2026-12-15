using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Baladi.SharedContracts.Ai;

public sealed record AiTool(string Name, string Description, string ParametersJson);

public sealed class AiChatSettings
{
    public required string Endpoint { get; init; }
    public required string ApiKey { get; init; }
    public required string Model { get; init; }
    public int TimeoutSeconds { get; init; } = 25;
}

public sealed class AiChatOutcome
{
    public bool UsedExternalAi { get; init; }
    public string Text { get; init; } = string.Empty;
    public string? Failure { get; init; }
    public int? StatusCode { get; init; }
    public string? ProviderMessage { get; init; }
}

public static class AiProviderError
{
    public static (string Kind, string? Message) Describe(int statusCode, string? body)
    {
        var message = SafeMessage(body);
        var kind = statusCode switch
        {
            401 or 403 => "authentication",
            404 => "invalid-model",
            429 => "quota",
            408 => "unavailable",
            >= 500 => "unavailable",
            400 when message is not null && message.Contains("model", StringComparison.OrdinalIgnoreCase) => "invalid-model",
            _ => "provider"
        };
        return (kind, message);
    }

    public static string? SafeMessage(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        var text = body;
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("error", out var error)
                && error.TryGetProperty("message", out var message))
            {
                text = message.GetString() ?? string.Empty;
            }
            else
            {
                return null;
            }
        }
        catch (JsonException)
        {
            return null;
        }

        text = Regex.Replace(text, @"AIza[0-9A-Za-z_\-]{10,}", "[redacted]");
        text = Regex.Replace(text, @"Bearer\s+\S+", "Bearer [redacted]", RegexOptions.IgnoreCase);
        text = text.Trim();
        if (text.Length == 0)
        {
            return null;
        }

        return text.Length <= 300 ? text : text[..300];
    }
}

/// <summary>
/// Server-side chat completion with tool calls. The API key never leaves this request.
/// </summary>
public static class MunicipalAiChat
{
    public static async Task<AiChatOutcome> CompleteAsync(
        HttpClient client,
        AiChatSettings settings,
        string systemPrompt,
        IReadOnlyList<(string Role, string Text)> history,
        string question,
        IReadOnlyList<AiTool> tools,
        Func<string, string, CancellationToken, Task<string>> executeTool,
        CancellationToken cancellationToken)
    {
        var messages = new List<JsonElement>();
        messages.Add(Message("system", systemPrompt));
        foreach (var turn in history.TakeLast(8))
        {
            if (turn.Role is "user" or "assistant")
            {
                messages.Add(Message(turn.Role, turn.Text));
            }
        }

        messages.Add(Message("user", question));
        var toolPayload = tools.Select(tool => new
        {
            type = "function",
            function = new
            {
                name = tool.Name,
                description = tool.Description,
                parameters = JsonSerializer.Deserialize<JsonElement>(tool.ParametersJson)
            }
        }).ToArray();

        for (var round = 0; round < 4; round++)
        {
            JsonDocument document;
            try
            {
                document = await PostAsync(client, settings, messages, toolPayload, cancellationToken);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return Failed("timeout");
            }
            catch (AiProviderException exception)
            {
                return Failed(exception.Kind, exception.StatusCode, exception.SafeMessage);
            }
            catch (HttpRequestException)
            {
                return Failed("network");
            }

            using (document)
            {
                if (!document.RootElement.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
                {
                    return Failed("empty");
                }

                var message = choices[0].GetProperty("message");
                if (message.TryGetProperty("tool_calls", out var calls) && calls.ValueKind == JsonValueKind.Array && calls.GetArrayLength() > 0)
                {
                    messages.Add(message.Clone());
                    foreach (var call in calls.EnumerateArray())
                    {
                        var id = call.GetProperty("id").GetString() ?? Guid.NewGuid().ToString("N");
                        var function = call.GetProperty("function");
                        var name = function.GetProperty("name").GetString() ?? "";
                        var arguments = function.TryGetProperty("arguments", out var args) ? args.GetString() ?? "{}" : "{}";
                        string result;
                        try
                        {
                            result = await executeTool(name, arguments, cancellationToken);
                        }
                        catch (Exception)
                        {
                            result = "{\"error\":\"The tool could not be completed.\"}";
                        }

                        if (result.Length > 6000)
                        {
                            result = result[..6000];
                        }

                        messages.Add(JsonSerializer.SerializeToElement(new
                        {
                            role = "tool",
                            tool_call_id = id,
                            content = result
                        }));
                    }

                    continue;
                }

                var text = message.TryGetProperty("content", out var content) ? ReadContent(content) : null;
                if (string.IsNullOrWhiteSpace(text))
                {
                    return Failed("empty");
                }

                return new AiChatOutcome { UsedExternalAi = true, Text = text.Trim() };
            }
        }

        return Failed("tool-limit");
    }

    private static async Task<JsonDocument> PostAsync(HttpClient client, AiChatSettings settings, List<JsonElement> messages, object tools, CancellationToken cancellationToken)
    {
        var includeTools = tools is Array { Length: > 0 };
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(settings.TimeoutSeconds, 5, 40)));
            using var request = new HttpRequestMessage(HttpMethod.Post, settings.Endpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey);
            object payload = includeTools
                ? new { model = settings.Model, temperature = 0.2, messages, tools }
                : new { model = settings.Model, temperature = 0.2, messages };
            request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

            using var response = await client.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                var described = AiProviderError.Describe((int)response.StatusCode, body);
                var retry = described.Kind is "quota" or "unavailable";
                if (retry && attempt < 3)
                {
                    await Task.Delay(TimeSpan.FromSeconds(attempt), cancellationToken);
                    continue;
                }

                throw new AiProviderException((int)response.StatusCode, described.Kind, described.Message);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        }

        throw new HttpRequestException("AI provider did not respond.");
    }

    private static string? ReadContent(JsonElement content)
    {
        if (content.ValueKind == JsonValueKind.String)
        {
            return content.GetString();
        }

        if (content.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var builder = new StringBuilder();
        foreach (var part in content.EnumerateArray())
        {
            if (part.ValueKind == JsonValueKind.String)
            {
                builder.Append(part.GetString());
            }
            else if (part.TryGetProperty("text", out var text))
            {
                builder.Append(text.GetString());
            }
        }

        return builder.Length == 0 ? null : builder.ToString();
    }

    private static JsonElement Message(string role, string content) =>
        JsonSerializer.SerializeToElement(new { role, content });

    private static AiChatOutcome Failed(string failure, int? statusCode = null, string? providerMessage = null) =>
        new() { UsedExternalAi = false, Failure = failure, StatusCode = statusCode, ProviderMessage = providerMessage };
}

public sealed class AiProviderException : Exception
{
    public AiProviderException(int statusCode, string kind, string? safeMessage)
        : base($"{kind} ({statusCode})")
    {
        StatusCode = statusCode;
        Kind = kind;
        SafeMessage = safeMessage;
    }

    public int StatusCode { get; }
    public string Kind { get; }
    public string? SafeMessage { get; }
}