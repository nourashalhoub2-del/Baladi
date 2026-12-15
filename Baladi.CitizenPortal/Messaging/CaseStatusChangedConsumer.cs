using Baladi.CitizenPortal.Services;
using Baladi.SharedContracts.Messages;
using Microsoft.Extensions.Options;

namespace Baladi.CitizenPortal.Messaging;

public sealed class CaseStatusChangedConsumer : ReliableConsumer<CaseStatusChanged>
{
    public CaseStatusChangedConsumer(RabbitMqConnection connection, RabbitMqTopology topology,
        IOptions<RabbitMqOptions> options, IServiceScopeFactory scopeFactory,
        ILogger<CaseStatusChangedConsumer> logger)
        : base(connection, topology, options.Value, scopeFactory, logger,
            options.Value.CitizenQueue, options.Value.CaseStatusChangedRoutingKey) { }

    protected override Guid MessageId(CaseStatusChanged message) => message.MessageId;
    protected override Guid ReportId(CaseStatusChanged message) => message.ReportId;

    protected override async Task<string> ProcessAsync(CaseStatusChanged message, IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<IReportStatusService>();
        return (await service.ProcessAsync(message, cancellationToken)).ToString();
    }
}
