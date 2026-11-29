using Baladi.MunicipalityDesk.Services;
using Baladi.SharedContracts.Messages;
using Microsoft.Extensions.Options;

namespace Baladi.MunicipalityDesk.Messaging;

public sealed class PaymentEventConsumer : ReliableConsumer<PaymentEvent>
{
    public PaymentEventConsumer(RabbitMqConnection connection, RabbitMqTopology topology,
        IOptions<RabbitMqOptions> options, IServiceScopeFactory scopeFactory,
        ILogger<PaymentEventConsumer> logger)
        : base(connection, topology, options.Value, scopeFactory, logger,
            options.Value.MunicipalityPaymentsQueue, options.Value.PaymentEventRoutingKey)
    {
    }

    protected override Guid MessageId(PaymentEvent message) => message.MessageId;
    protected override Guid ReportId(PaymentEvent message) => message.ReportId;

    protected override async Task<string> ProcessAsync(PaymentEvent message, IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var apply = services.GetRequiredService<DeskOperationsService>();
        await apply.ApplyPaymentEventAsync(message, cancellationToken);
        return message.EventName;
    }
}