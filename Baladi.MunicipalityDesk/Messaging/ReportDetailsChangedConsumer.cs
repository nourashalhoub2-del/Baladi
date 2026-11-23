using Baladi.MunicipalityDesk.Services;
using Baladi.SharedContracts.Messages;
using Microsoft.Extensions.Options;

namespace Baladi.MunicipalityDesk.Messaging;

public sealed class ReportDetailsChangedConsumer : ReliableConsumer<ReportDetailsChanged>
{
    public ReportDetailsChangedConsumer(RabbitMqConnection connection, RabbitMqTopology topology,
        IOptions<RabbitMqOptions> options, IServiceScopeFactory scopeFactory,
        ILogger<ReportDetailsChangedConsumer> logger)
        : base(connection, topology, options.Value, scopeFactory, logger,
            options.Value.MunicipalityQueue, options.Value.ReportDetailsChangedRoutingKey) { }

    protected override Guid MessageId(ReportDetailsChanged message) => message.MessageId;
    protected override Guid ReportId(ReportDetailsChanged message) => message.ReportId;

    protected override async Task<string> ProcessAsync(ReportDetailsChanged message, IServiceProvider services,
        CancellationToken cancellationToken)
    {
        return await services.GetRequiredService<ICaseService>().ApplyReportDetailsChangedAsync(message, cancellationToken);
    }
}