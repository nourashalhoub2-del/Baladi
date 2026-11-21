using Baladi.MunicipalityDesk.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RabbitMQ.Client.Exceptions;

namespace Baladi.MunicipalityDesk.Messaging;

public sealed class OutboxPublisherService(
    IServiceScopeFactory scopeFactory, IMessagePublisher publisher,
    ILogger<OutboxPublisherService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Bound each pass, with a fresh scope/transaction for each message.
                for (var i = 0; i < 20 && !stoppingToken.IsCancellationRequested; i++)
                    if (!await DispatchOneAsync(stoppingToken)) break;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception)
            {
                logger.LogWarning("Outbox database pass failed ({FailureType}); pending messages remain in SQL Server.",
                    exception.GetType().Name);
            }
            try { await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    private async Task<bool> DispatchOneAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MunicipalityDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Serialize dispatchers across processes sharing this app's database.
        // SQL releases this transaction-owned lock on commit, rollback or connection loss.
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = transaction.GetDbTransaction();
        command.CommandText = "DECLARE @result int; EXEC @result = sys.sp_getapplock " +
            "@Resource=N'Baladi.OutboxDispatcher', @LockMode='Exclusive', " +
            "@LockOwner='Transaction', @LockTimeout=0; SELECT @result;";
        var lockResult = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
        if (lockResult < 0) return false;

        var now = DateTimeOffset.UtcNow;
        var message = await db.OutboxMessages
            .Where(item => item.PublishedAtUtc == null
                && (item.NextAttemptAtUtc == null || item.NextAttemptAtUtc <= now))
            .OrderBy(item => item.NextAttemptAtUtc).ThenBy(item => item.CreatedAtUtc)
            .ThenBy(item => item.MessageId).FirstOrDefaultAsync(cancellationToken);
        if (message is null) return false;

        if (message.Attempts < int.MaxValue) message.Attempts++;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            await publisher.PublishStoredAsync(message.MessageId, message.MessageType,
                message.RoutingKey, message.Payload, timeout.Token);
            message.PublishedAtUtc = DateTimeOffset.UtcNow;
            message.NextAttemptAtUtc = null;
            message.LastError = null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            // Avoid persisting credentials, connection strings or event payloads in diagnostics.
            var reason = exception switch
            {
                PublishException { IsReturn: true } => "Unroutable: broker returned the mandatory publication.",
                PublishException => "Broker negatively acknowledged publication.",
                OperationCanceledException or TimeoutException => "Publication confirmation timed out.",
                BrokerUnreachableException => "Broker connection could not be established.",
                AlreadyClosedException => "Broker channel or connection closed.",
                System.Text.Json.JsonException or ArgumentException => "Stored event payload or envelope is invalid.",
                _ => "Publication unconfirmed; inspect application infrastructure."
            };
            message.LastError = $"{exception.GetType().Name}: {reason}";
            var delay = TimeSpan.FromSeconds(Math.Min(300, 5 * Math.Pow(2, Math.Min(message.Attempts - 1, 6))));
            message.NextAttemptAtUtc = DateTimeOffset.UtcNow.Add(delay);
            logger.LogWarning("Outbox {MessageId} attempt {Attempt} failed ({FailureType}); retry in {Delay} seconds.",
                message.MessageId, message.Attempts, exception.GetType().Name, delay.TotalSeconds);
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        // Crash after confirmation but before commit can cause duplicate publication.
        return true;
    }
}
