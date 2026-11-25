using System.Text.Json;
using Baladi.SharedContracts.Messages;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Baladi.MunicipalityDesk.Messaging;

public sealed class RabbitMqPublisher : IMessagePublisher, IAsyncDisposable
{
    private readonly RabbitMqConnection _connection;
    private readonly RabbitMqTopology _topology;
    private readonly RabbitMqOptions _options;
    private readonly ILogger<RabbitMqPublisher> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IChannel? _channel;
    private bool _disposed;

    public RabbitMqPublisher(
        RabbitMqConnection connection,
        RabbitMqTopology topology,
        IOptions<RabbitMqOptions> options,
        ILogger<RabbitMqPublisher> logger)
    {
        _connection = connection;
        _topology = topology;
        _options = options.Value;
        _logger = logger;
    }

    public Task PublishAsync<TMessage>(
        TMessage message, string routingKey, CancellationToken cancellationToken = default)
        where TMessage : class
    {
        ArgumentNullException.ThrowIfNull(message);
        var id = message switch
        {
            ReportCreated report => report.MessageId,
            CaseStatusChanged status => status.MessageId,
            ReportDetailsChanged details => details.MessageId,
            ReportCancelled cancelled => cancelled.MessageId,
            Baladi.SharedContracts.Finance.BillingAccountPublished account => account.MessageId,
            Baladi.SharedContracts.Finance.TaxChargeChanged charge => charge.MessageId,
            Baladi.SharedContracts.Finance.TaxPaymentSubmitted payment => payment.MessageId,
            Baladi.SharedContracts.Appointments.AppointmentRequested appointment => appointment.MessageId,
            Baladi.SharedContracts.Appointments.AppointmentChanged appointment => appointment.MessageId,
            Baladi.SharedContracts.Permits.PermitRequestSubmitted permit => permit.MessageId,
            Baladi.SharedContracts.Permits.PermitInformationSubmitted permit => permit.MessageId,
            Baladi.SharedContracts.Permits.PermitRequestChanged permit => permit.MessageId,
            _ => throw new ArgumentException("Unsupported event type.", nameof(message))
        };
        return PublishStoredAsync(id, typeof(TMessage).Name, routingKey,
            JsonSerializer.Serialize(message), cancellationToken);
    }

    public async Task PublishStoredAsync(Guid messageId, string messageType, string routingKey,
        string payload, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(routingKey);
        using var document = JsonDocument.Parse(payload);
        if (messageId == Guid.Empty || document.RootElement.GetProperty("MessageId").GetGuid() != messageId)
            throw new ArgumentException("Stored payload and envelope MessageId must match.");
        var correlationId = (document.RootElement.TryGetProperty("AggregateId", out var aggregate)
            ? aggregate : document.RootElement.GetProperty("ReportId")).GetGuid().ToString();

        await _gate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            await _topology.InitializeAsync(cancellationToken);

            var connection = await _connection.GetConnectionAsync(cancellationToken);
            if (_channel is null || !_channel.IsOpen)
            {
                if (_channel is not null)
                {
                    await _channel.DisposeAsync();
                }

                // The awaited publish completes only after confirmation, or throws on nack/return.
                var channelOptions = new CreateChannelOptions(
                    publisherConfirmationsEnabled: true,
                    publisherConfirmationTrackingEnabled: true);
                _channel = await connection.CreateChannelAsync(channelOptions, cancellationToken);
            }

            var properties = new BasicProperties
            {
                MessageId = messageId.ToString(),
                CorrelationId = correlationId,
                ContentType = "application/json",
                ContentEncoding = "utf-8",
                Persistent = true,
                Type = messageType
            };

            var body = System.Text.Encoding.UTF8.GetBytes(payload);
            using var publishTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            publishTimeout.CancelAfter(TimeSpan.FromSeconds(15));

            await _channel.BasicPublishAsync(
                exchange: _options.ExchangeName,
                routingKey: routingKey,
                mandatory: true,
                basicProperties: properties,
                body: body,
                cancellationToken: publishTimeout.Token);

            _logger.LogInformation(
                "RabbitMQ confirmed message {MessageId} ({MessageType}) with routing key {RoutingKey}.",
                messageId, messageType, routingKey);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Publishing message {MessageId} was cancelled.", messageId);
            throw;
        }
        catch (Exception exception)
        {
            // Mandatory returns, negative confirmations, and connection failures reach the caller.
            // The outbox retries with the same ID: a timeout may already have reached the broker.
            _logger.LogError(exception,
                "RabbitMQ publish failed for message {MessageId} with routing key {RoutingKey}.",
                messageId, routingKey);
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_channel is not null)
            {
                try
                {
                    if (_channel.IsOpen)
                    {
                        await _channel.CloseAsync();
                    }
                }
                finally
                {
                    await _channel.DisposeAsync();
                }
            }
        }
        finally
        {
            _gate.Release();
        }
    }
}
