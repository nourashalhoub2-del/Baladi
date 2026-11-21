namespace Baladi.MunicipalityDesk.Messaging;

public interface IMessagePublisher
{
    Task PublishStoredAsync(Guid messageId, string messageType, string routingKey, string payload,
        CancellationToken cancellationToken = default);

    Task PublishAsync<TMessage>(
        TMessage message, string routingKey, CancellationToken cancellationToken = default)
        where TMessage : class;
}
