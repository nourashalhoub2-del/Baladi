using Baladi.MunicipalityDesk.Services;
using Baladi.SharedContracts.Messages;
using Microsoft.Extensions.Options;

namespace Baladi.MunicipalityDesk.Messaging;

public sealed class ReportCreatedConsumer : ReliableConsumer<ReportCreated>
{
    public ReportCreatedConsumer(RabbitMqConnection connection, RabbitMqTopology topology,
        IOptions<RabbitMqOptions> options, IServiceScopeFactory scopeFactory,
        ILogger<ReportCreatedConsumer> logger)
        : base(connection, topology, options.Value, scopeFactory, logger,
            options.Value.MunicipalityQueue, options.Value.ReportCreatedRoutingKey) { }

    protected override Guid MessageId(ReportCreated message) => message.MessageId;
    protected override Guid ReportId(ReportCreated message) => message.ReportId;

    protected override async Task<string> ProcessAsync(ReportCreated message, IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<ICaseService>();
        return await service.CreateFromReportAsync(message, cancellationToken) ? "Created" : "Duplicate";
    }
}
