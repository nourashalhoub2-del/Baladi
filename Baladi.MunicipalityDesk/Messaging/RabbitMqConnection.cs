using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Baladi.MunicipalityDesk.Messaging;

public sealed class RabbitMqConnection : IAsyncDisposable
{
    private readonly ConnectionFactory _factory;
    private readonly ILogger<RabbitMqConnection> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;
    private bool _disposed;

    public RabbitMqConnection(
        IOptions<RabbitMqOptions> options,
        IHostEnvironment environment,
        ILogger<RabbitMqConnection> logger)
    {
        var settings = options.Value;
        _logger = logger;
        _factory = new ConnectionFactory
        {
            HostName = settings.HostName,
            Port = settings.Port,
            UserName = settings.UserName,
            Password = settings.Password,
            VirtualHost = settings.VirtualHost,
            ClientProvidedName = environment.ApplicationName,
            AutomaticRecoveryEnabled = true,
            TopologyRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(5),
            RequestedConnectionTimeout = TimeSpan.FromSeconds(10),
            HandshakeContinuationTimeout = TimeSpan.FromSeconds(10)
        };
    }

    public async Task<IConnection> GetConnectionAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_connection is not null)
            {
                if (!_connection.IsOpen)
                {
                    throw new InvalidOperationException(
                        "RabbitMQ connection is unavailable; automatic recovery is in progress.");
                }

                return _connection;
            }

            try
            {
                _connection = await _factory.CreateConnectionAsync(cancellationToken);
                _connection.ConnectionShutdownAsync += (_, args) =>
                {
                    if (args.Initiator == ShutdownInitiator.Application)
                    {
                        _logger.LogInformation("RabbitMQ connection closed by the application.");
                    }
                    else
                    {
                        _logger.LogWarning("RabbitMQ connection lost: {Reason}. Recovery is enabled.",
                            args.ReplyText);
                    }

                    return Task.CompletedTask;
                };
                _connection.RecoverySucceededAsync += (_, _) =>
                {
                    _logger.LogInformation("RabbitMQ connection and topology recovery succeeded.");
                    return Task.CompletedTask;
                };
                _connection.ConnectionRecoveryErrorAsync += (_, args) =>
                {
                    _logger.LogError(args.Exception, "RabbitMQ automatic recovery failed.");
                    return Task.CompletedTask;
                };

                _logger.LogInformation("RabbitMQ connection established for {Application}.",
                    _factory.ClientProvidedName);
                return _connection;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Could not connect to RabbitMQ at {Host}:{Port}.",
                    _factory.HostName, _factory.Port);
                throw;
            }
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
            if (_connection is not null)
            {
                try
                {
                    if (_connection.IsOpen)
                    {
                        await _connection.CloseAsync();
                    }
                }
                finally
                {
                    await _connection.DisposeAsync();
                }
            }
        }
        finally
        {
            _gate.Release();
        }
    }
}
