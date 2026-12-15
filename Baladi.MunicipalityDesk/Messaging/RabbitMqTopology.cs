using Microsoft.Extensions.Options;
using Baladi.SharedContracts.Finance;
using Baladi.SharedContracts.Permits;
using RabbitMQ.Client;

namespace Baladi.MunicipalityDesk.Messaging;

public sealed class RabbitMqTopology : IAsyncDisposable
{
    private readonly RabbitMqConnection _connection;
    private readonly RabbitMqOptions _options;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IChannel? _channel;
    private bool _initialized;
    private bool _disposed;

    public RabbitMqTopology(RabbitMqConnection connection, IOptions<RabbitMqOptions> options)
    {
        _connection = connection;
        _options = options.Value;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_initialized && _channel is { IsOpen: true })
            {
                return;
            }

            if (_channel is not null)
            {
                await _channel.DisposeAsync();
            }

            var connection = await _connection.GetConnectionAsync(cancellationToken);
            _channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

            await _channel.ExchangeDeclareAsync(
                exchange: _options.ExchangeName,
                type: ExchangeType.Topic,
                durable: true,
                autoDelete: false,
                cancellationToken: cancellationToken);

            await _channel.QueueDeclareAsync(
                queue: _options.MunicipalityQueue,
                durable: true,
                exclusive: false,
                autoDelete: false,
                cancellationToken: cancellationToken);
            await _channel.QueueDeclareAsync(
                queue: _options.CitizenQueue,
                durable: true,
                exclusive: false,
                autoDelete: false,
                cancellationToken: cancellationToken);

            await _channel.QueueBindAsync(
                queue: _options.MunicipalityQueue,
                exchange: _options.ExchangeName,
                routingKey: _options.ReportCreatedRoutingKey,
                cancellationToken: cancellationToken);
            await _channel.QueueBindAsync(
                queue: _options.MunicipalityQueue,
                exchange: _options.ExchangeName,
                routingKey: _options.ReportDetailsChangedRoutingKey,
                cancellationToken: cancellationToken);
            await _channel.QueueBindAsync(
                queue: _options.MunicipalityQueue,
                exchange: _options.ExchangeName,
                routingKey: _options.ReportCancelledRoutingKey,
                cancellationToken: cancellationToken);
            await _channel.QueueBindAsync(
                queue: _options.CitizenQueue,
                exchange: _options.ExchangeName,
                routingKey: _options.CaseStatusChangedRoutingKey,
                cancellationToken: cancellationToken);
            await _channel.QueueDeclareAsync(
                queue: _options.CitizenContentQueue,
                durable: true,
                exclusive: false,
                autoDelete: false,
                cancellationToken: cancellationToken);
            await _channel.QueueBindAsync(
                queue: _options.CitizenContentQueue,
                exchange: _options.ExchangeName,
                routingKey: _options.PublicContentRoutingKey,
                cancellationToken: cancellationToken);
            await _channel.QueueDeclareAsync(
                queue: _options.MunicipalityOperationsQueue,
                durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
            await _channel.QueueDeclareAsync(
                queue: _options.CitizenOperationsQueue,
                durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
            await _channel.QueueBindAsync(
                queue: _options.MunicipalityOperationsQueue,
                exchange: _options.ExchangeName,
                routingKey: _options.CitizenOperationRoutingKey,
                cancellationToken: cancellationToken);
            await _channel.QueueBindAsync(
                queue: _options.CitizenOperationsQueue,
                exchange: _options.ExchangeName,
                routingKey: _options.MunicipalityOperationRoutingKey,
                cancellationToken: cancellationToken);
            await _channel.QueueDeclareAsync(
                queue: _options.MunicipalityPaymentsQueue,
                durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
            await _channel.QueueBindAsync(
                queue: _options.MunicipalityPaymentsQueue,
                exchange: _options.ExchangeName,
                routingKey: _options.PaymentEventRoutingKey,
                cancellationToken: cancellationToken);

            foreach (var (queue, key) in new[]
            {
                (FinanceRoutes.MunicipalQueue, FinanceRoutes.Account), (FinanceRoutes.MunicipalQueue, FinanceRoutes.Payment),
                (FinanceRoutes.CitizenQueue, FinanceRoutes.Charge),
                (PermitRoutes.MunicipalQueue, PermitRoutes.Submitted),
                (PermitRoutes.MunicipalQueue, PermitRoutes.Information),
                (PermitRoutes.CitizenQueue, PermitRoutes.Changed)
            })
            {
                await _channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
                await _channel.QueueBindAsync(queue, _options.ExchangeName, key, cancellationToken: cancellationToken);
            }

            await RabbitMqReliabilityTopology.DeclareAsync(_channel, _options, cancellationToken);

            // Keep this channel open so the client can recover its topology after a disconnect.
            _initialized = true;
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

