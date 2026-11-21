using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RabbitMQ.Client;

namespace Baladi.MunicipalityDesk.Messaging;

public static class ConsumerFailurePolicy
{
    public const int MaxRetries = 3;
    public const int RetryDelayMilliseconds = 5000;
    public const string RetryCountHeader = "x-baladi-retry-count";

    public static bool IsPermanent(Exception exception) => exception switch
    {
        JsonException or ValidationException or KeyNotFoundException => true,
        SqlException sql => IsPermanentSql(sql),
        DbUpdateException { InnerException: SqlException sql } => IsPermanentSql(sql),
        _ => false // Unexpected errors also get bounded retries; none are silently discarded.
    };

    private static bool IsPermanentSql(SqlException sql) =>
        sql.Errors.Cast<SqlError>().Any(error => error.Number is 2601 or 2627 or 515 or 547 or 8152 or 2628);

    // Deliberately exclude exception.Message/SQL text/payload from logs and diagnostic headers.
    public static string Reason(Exception exception) => exception switch
    {
        JsonException => "MalformedJsonOrMissingProperties",
        ValidationException => "InvalidOrConflictingMessage",
        KeyNotFoundException => "UnknownReportIdentifier",
        DbUpdateConcurrencyException => "ConcurrentDatabaseUpdate",
        SqlException or DbUpdateException => "DatabaseProcessingFailure",
        TimeoutException => "ProcessingTimeout",
        _ => "UnexpectedProcessingFailure"
    };

    public static int ReadRetryCount(IReadOnlyBasicProperties properties, string retryQueue)
    {
        var count = 0L;
        if (properties.Headers is { } headers)
        {
            if (headers.TryGetValue(RetryCountHeader, out var value))
            {
                count = ReadNonnegativeNumber(value);
            }
            // Broker-generated expiration history prevents a missing application header resetting retries.
            if (headers.TryGetValue("x-death", out var deaths) && deaths is IEnumerable<object> entries)
            {
                foreach (var entry in entries.OfType<IDictionary<string, object?>>())
                {
                    if (entry.TryGetValue("queue", out var queue) && HeaderText(queue) == retryQueue
                        && entry.TryGetValue("reason", out var reason) && HeaderText(reason) == "expired"
                        && entry.TryGetValue("count", out var deathCount))
                    {
                        count = Math.Max(count, ReadNonnegativeNumber(deathCount));
                    }
                }
            }
        }
        return (int)Math.Min(count, MaxRetries);
    }

    private static long ReadNonnegativeNumber(object? value) => value switch
    {
        byte number => number,
        short number when number >= 0 => number,
        int number when number >= 0 => number,
        long number when number >= 0 => number,
        _ => throw new ValidationException("Invalid retry-count metadata.")
    };

    public static string? HeaderText(object? value) => value switch
    {
        byte[] bytes => Encoding.UTF8.GetString(bytes),
        string text => text,
        _ => null
    };

    public static BasicProperties ForwardProperties(IReadOnlyBasicProperties original, int retryCount,
        string originalExchange, string originalRoutingKey, Exception exception, bool exhausted)
    {
        var properties = new BasicProperties(original);
        var headers = original.Headers is null
            ? new Dictionary<string, object?>()
            : new Dictionary<string, object?>(original.Headers);
        headers[RetryCountHeader] = retryCount;
        headers.TryAdd("x-baladi-original-exchange", originalExchange);
        headers.TryAdd("x-baladi-original-routing-key", originalRoutingKey);
        headers["x-baladi-failure-reason"] = Reason(exception);
        headers["x-baladi-failure-type"] = exception.GetType().Name;
        headers["x-baladi-failed-at-utc"] = DateTimeOffset.UtcNow.ToString("O");
        headers["x-baladi-retries-exhausted"] = exhausted;
        // A caller's per-message expiration must not erase a retained failure or defeat the queue delay.
        if (original.Expiration is not null)
        {
            headers.TryAdd("x-baladi-original-expiration", original.Expiration);
            properties.Expiration = null;
        }
        // RabbitMQ validates user-id against the forwarding connection; retain origin as metadata instead.
        if (original.UserId is not null)
        {
            headers.TryAdd("x-baladi-original-user-id", original.UserId);
            properties.UserId = null;
        }
        properties.Headers = headers;
        properties.Persistent = true;
        return properties;
    }
}

