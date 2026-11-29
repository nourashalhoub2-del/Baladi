using Baladi.MunicipalityDesk.Services;
using Baladi.SharedContracts.Messages;
using Microsoft.Extensions.Options;

namespace Baladi.MunicipalityDesk.Messaging;

public sealed class CivicOperationConsumer : ReliableConsumer<CivicOperation>
{
    public CivicOperationConsumer(RabbitMqConnection connection, RabbitMqTopology topology,
        IOptions<RabbitMqOptions> options, IServiceScopeFactory scopeFactory,
        ILogger<CivicOperationConsumer> logger)
        : base(connection, topology, options.Value, scopeFactory, logger,
            options.Value.MunicipalityOperationsQueue, options.Value.CitizenOperationRoutingKey)
    {
    }

    protected override Guid MessageId(CivicOperation message) => message.MessageId;
    protected override Guid ReportId(CivicOperation message) => message.ReportId;

    protected override async Task<string> ProcessAsync(CivicOperation message, IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var apply = services.GetRequiredService<DeskOperationsService>();
        await apply.ApplyAsync(message, cancellationToken);
        return message.Kind;
    }
}