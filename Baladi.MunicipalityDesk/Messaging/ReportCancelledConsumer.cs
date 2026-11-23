using Baladi.MunicipalityDesk.Services;
using Baladi.SharedContracts.Messages;
using Microsoft.Extensions.Options;

namespace Baladi.MunicipalityDesk.Messaging;

public sealed class ReportCancelledConsumer : ReliableConsumer<ReportCancelled>
{
    public ReportCancelledConsumer(RabbitMqConnection connection, RabbitMqTopology topology,
        IOptions<RabbitMqOptions> options, IServiceScopeFactory scopeFactory,
        ILogger<ReportCancelledConsumer> logger)
        : base(connection, topology, options.Value, scopeFactory, logger,
            options.Value.MunicipalityQueue, options.Value.ReportCancelledRoutingKey) { }

    protected override Guid MessageId(ReportCancelled message) => message.MessageId;
    protected override Guid ReportId(ReportCancelled message) => message.ReportId;

    protected override async Task<string> ProcessAsync(ReportCancelled message, IServiceProvider services,
        CancellationToken cancellationToken)
    {
        return await services.GetRequiredService<ICaseService>().ApplyReportCancelledAsync(message, cancellationToken);
    }
}