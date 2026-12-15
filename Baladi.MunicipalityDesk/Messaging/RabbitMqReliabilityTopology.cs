using RabbitMQ.Client;
using Baladi.SharedContracts.Finance;
using Baladi.SharedContracts.Permits;

namespace Baladi.MunicipalityDesk.Messaging;

public static class RabbitMqReliabilityTopology
{
    public static string RetryExchange(string eventsExchange) => eventsExchange + ".retry.v2";
    public static string DeadLetterExchange(string eventsExchange) => eventsExchange + ".deadletter";
    private static string Stem(string queue) => queue.EndsWith(".queue", StringComparison.Ordinal) ? queue[..^6] : queue;
    public static string RetryQueue(string queue, string routingKey) =>
        $"{Stem(queue)}.{routingKey.Replace(".", "_")}.retry.queue";
    public static string DeadLetterQueue(string queue) => Stem(queue) + ".dlq";

    public static async Task DeclareAsync(IChannel channel, RabbitMqOptions options, CancellationToken cancellationToken)
    {
        await channel.ExchangeDeclareAsync(RetryExchange(options.ExchangeName), ExchangeType.Direct,
            durable: true, autoDelete: false, cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(DeadLetterExchange(options.ExchangeName), ExchangeType.Direct,
            durable: true, autoDelete: false, cancellationToken: cancellationToken);
        foreach (var (queue, key) in new[]
        {
            (options.MunicipalityQueue, options.ReportCreatedRoutingKey),
            (options.MunicipalityQueue, options.ReportDetailsChangedRoutingKey),
            (options.MunicipalityQueue, options.ReportCancelledRoutingKey),
            (options.CitizenQueue, options.CaseStatusChangedRoutingKey),
            (options.CitizenContentQueue, options.PublicContentRoutingKey),
            (options.MunicipalityOperationsQueue, options.CitizenOperationRoutingKey),
            (options.CitizenOperationsQueue, options.MunicipalityOperationRoutingKey),
            (options.MunicipalityPaymentsQueue, options.PaymentEventRoutingKey),
            (FinanceRoutes.MunicipalQueue, FinanceRoutes.Account),
            (FinanceRoutes.MunicipalQueue, FinanceRoutes.Payment),
            (FinanceRoutes.CitizenQueue, FinanceRoutes.Charge),
                (PermitRoutes.MunicipalQueue, PermitRoutes.Submitted),
                (PermitRoutes.MunicipalQueue, PermitRoutes.Information),
                (PermitRoutes.CitizenQueue, PermitRoutes.Changed)
        })
        {
            // Versioned retry topology leaves existing queues untouched. Omitting a forced routing
            // key preserves each message's original key when the shared retry queue expires it.
            // Quorum at-least-once dead-lettering confirms the TTL transfer back to the work queue.
            var retryArguments = new Dictionary<string, object?>
            {
                ["x-queue-type"] = "quorum",
                ["x-message-ttl"] = ConsumerFailurePolicy.RetryDelayMilliseconds,
                ["x-dead-letter-exchange"] = options.ExchangeName,
                ["x-dead-letter-strategy"] = "at-least-once",
                ["x-overflow"] = "reject-publish"
            };
            var retryQueue = RetryQueue(queue, key);
            await channel.QueueDeclareAsync(retryQueue, durable: true, exclusive: false,
                autoDelete: false, arguments: retryArguments, cancellationToken: cancellationToken);
            await channel.QueueBindAsync(retryQueue, RetryExchange(options.ExchangeName), key,
                cancellationToken: cancellationToken);
            await channel.QueueDeclareAsync(DeadLetterQueue(queue), durable: true, exclusive: false,
                autoDelete: false, arguments: new Dictionary<string, object?> { ["x-queue-type"] = "quorum" },
                cancellationToken: cancellationToken);
            await channel.QueueBindAsync(DeadLetterQueue(queue), DeadLetterExchange(options.ExchangeName), key,
                cancellationToken: cancellationToken);
        }
    }
}

