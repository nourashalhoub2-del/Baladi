using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Baladi.MunicipalityDesk.Messaging;

public abstract class ReliableConsumer<TMessage> : BackgroundService where TMessage : class
{
    private readonly RabbitMqConnection _connection;
    private readonly RabbitMqTopology _topology;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger _logger;
    private readonly RabbitMqOptions _options;
    private readonly string _queue;
    private readonly string _routingKey;

    protected ReliableConsumer(RabbitMqConnection connection, RabbitMqTopology topology, RabbitMqOptions options,
        IServiceScopeFactory scopeFactory, ILogger logger, string queue, string routingKey)
    {
        _connection = connection;
        _topology = topology;
        _options = options;
        _scopeFactory = scopeFactory;
        _logger = logger;
        _queue = queue;
        _routingKey = routingKey;
    }

    protected virtual bool AcceptsRoutingKey(string routingKey) => routingKey == _routingKey;

    protected virtual async Task<string> DispatchAsync(byte[] body, string routingKey,
        IReadOnlyBasicProperties properties, IServiceProvider services, CancellationToken cancellationToken)
    {
        var message = JsonSerializer.Deserialize<TMessage>(body)
            ?? throw new ValidationException("Message must not be null.");
        ValidateEnvelope(properties, typeof(TMessage), MessageId(message), ReportId(message));
        return await ProcessAsync(message, services, cancellationToken);
    }

    protected abstract Guid MessageId(TMessage message);
    protected abstract Guid ReportId(TMessage message);
    protected abstract Task<string> ProcessAsync(TMessage message, IServiceProvider services, CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _topology.InitializeAsync(stoppingToken);
                var connection = await _connection.GetConnectionAsync(stoppingToken);
                await RunSessionAsync(connection, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogWarning("Consumer session for {Queue} interrupted ({FailureType}); unacknowledged messages are retained. Reconnecting in 5 seconds.",
                    _queue, exception.GetType().Name);
            }
            // Back off after infrastructure/forwarding failure. Never stop the web host or spin/requeue.
            try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
        _logger.LogInformation("Consumer for {Queue} stopped.", _queue);
    }

    private async Task RunSessionAsync(IConnection connection, CancellationToken stoppingToken)
    {
        var consumerOptions = new CreateChannelOptions(false, false, consumerDispatchConcurrency: 1);
        await using var channel = await connection.CreateChannelAsync(consumerOptions, stoppingToken);
        await using var forwarding = await connection.CreateChannelAsync(new CreateChannelOptions(true, true), stoppingToken);
        await channel.BasicQosAsync(0, 1, global: false, cancellationToken: stoppingToken);
        using var sessionCancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        using var handlerGate = new SemaphoreSlim(1, 1);
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.UnregisteredAsync += (_, _) => { ended.TrySetResult(); return Task.CompletedTask; };
        channel.ChannelShutdownAsync += (_, _) => { ended.TrySetResult(); return Task.CompletedTask; };
        forwarding.ChannelShutdownAsync += (_, _) => { ended.TrySetResult(); return Task.CompletedTask; };
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            try { await handlerGate.WaitAsync(sessionCancellation.Token); }
            catch (OperationCanceledException) when (sessionCancellation.IsCancellationRequested) { return; }
            try
            {
                await HandleAsync(channel, forwarding, delivery, sessionCancellation.Token);
            }
            catch (OperationCanceledException) when (sessionCancellation.IsCancellationRequested)
            {
                // No acknowledgement. Closing this channel returns the original delivery safely.
            }
            catch (Exception exception)
            {
                // Includes failed mandatory forwarding / missing confirmation / failed acknowledgement.
                _logger.LogWarning("Transport handling failed on {Queue} ({FailureType}); preserving original delivery and reopening consumer channels.",
                    _queue, exception.GetType().Name);
                ended.TrySetResult();
            }
            finally { handlerGate.Release(); }
        };
        try
        {
            await channel.BasicConsumeAsync(_queue, autoAck: false, consumer: consumer, cancellationToken: stoppingToken);
            _logger.LogInformation("{MessageType} consumer is listening on {Queue} with prefetch 1, manual acknowledgements, and delayed retries.",
                typeof(TMessage).Name, _queue);
            await ended.Task.WaitAsync(stoppingToken);
        }
        finally
        {
            sessionCancellation.Cancel();
            // Do not close/dispose channels concurrently with the delivery callback.
            await handlerGate.WaitAsync();
            try
            {
                if (channel.IsOpen) { await channel.CloseAsync(); }
                if (forwarding.IsOpen) { await forwarding.CloseAsync(); }
            }
            finally { handlerGate.Release(); }
        }
    }

    private async Task HandleAsync(IChannel channel, IChannel forwarding, BasicDeliverEventArgs delivery,
        CancellationToken cancellationToken)
    {
        // RabbitMQ owns delivery memory. Keep the exact original bytes for any awaited forward.
        var body = delivery.Body.ToArray();
        var retryCount = 0;
        string result;
        try
        {
            retryCount = ConsumerFailurePolicy.ReadRetryCount(delivery.BasicProperties,
                RabbitMqReliabilityTopology.RetryQueue(_queue, delivery.RoutingKey));
            if (delivery.Exchange != _options.ExchangeName || !AcceptsRoutingKey(delivery.RoutingKey) || body.Length > 1024 * 1024)
            {
                throw new ValidationException("Unexpected exchange, routing key, or oversized message.");
            }
            await using var scope = _scopeFactory.CreateAsyncScope();
            result = await DispatchAsync(body, delivery.RoutingKey, delivery.BasicProperties,
                scope.ServiceProvider, cancellationToken);
            // Database synchronization is durable; notifications are best effort hints only.
            try
            {
                await scope.ServiceProvider.GetRequiredService<Baladi.MunicipalityDesk.Notifications.UpdateNotifier>()
                    .NotifyAsync(body, cancellationToken);
            }
            catch (Exception notificationError)
            {
                _logger.LogWarning("Live notification unavailable ({FailureType}); saved data remains accessible on refresh.",
                    notificationError.GetType().Name);
            }

        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            var permanent = ConsumerFailurePolicy.IsPermanent(exception);
            var exhausted = !permanent && retryCount >= ConsumerFailurePolicy.MaxRetries;
            var deadLetter = permanent || exhausted;
            var nextCount = deadLetter ? retryCount : retryCount + 1;
            var properties = ConsumerFailurePolicy.ForwardProperties(delivery.BasicProperties, nextCount,
                delivery.Exchange, delivery.RoutingKey, exception, exhausted);
            var exchange = deadLetter
                ? RabbitMqReliabilityTopology.DeadLetterExchange(_options.ExchangeName)
                : RabbitMqReliabilityTopology.RetryExchange(_options.ExchangeName);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            // mandatory + tracked confirms: nack, unroutable return, and timeout must never ACK the original.
            await forwarding.BasicPublishAsync(exchange, delivery.RoutingKey, mandatory: true,
                basicProperties: properties, body: body, cancellationToken: timeout.Token);
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken: cancellationToken);
            _logger.LogWarning("Confirmed {Destination} for {MessageType} {MessageId}, report {ReportId}, retry count {RetryCount}, reason {Reason}; original delivery acknowledged.",
                deadLetter ? "DLQ" : "delayed retry", typeof(TMessage).Name,
                delivery.BasicProperties.MessageId, delivery.BasicProperties.CorrelationId, nextCount,
                ConsumerFailurePolicy.Reason(exception));
            return;
        }

        // Kept outside the processing catch: an ACK transport failure must not be reclassified as a business failure.
        await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken: cancellationToken);
        _logger.LogInformation("Acknowledged {MessageType} {MessageId}, report {ReportId}. Result: {Result}; retry count {RetryCount}.",
            typeof(TMessage).Name, delivery.BasicProperties.MessageId, delivery.BasicProperties.CorrelationId, result, retryCount);
    }

    protected static void ValidateEnvelope(IReadOnlyBasicProperties properties, Type messageType, Guid messageId, Guid businessId)
    {
        if (properties.ContentType is not null
            && !string.Equals(properties.ContentType, "application/json", StringComparison.OrdinalIgnoreCase))
        {
            throw new ValidationException("Unexpected content type.");
        }
        if (properties.Type is not null && properties.Type != messageType.Name)
        {
            throw new ValidationException("Unexpected message type.");
        }
        if (properties.MessageId is not null
            && (!Guid.TryParse(properties.MessageId, out var id) || id != messageId))
        {
            throw new ValidationException("Conflicting message identifier.");
        }
        if (properties.CorrelationId is not null
            && (!Guid.TryParse(properties.CorrelationId, out var reportId) || reportId != businessId))
        {
            throw new ValidationException("Conflicting report identifier.");
        }
    }
}


