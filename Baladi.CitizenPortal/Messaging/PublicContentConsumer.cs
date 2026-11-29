using Baladi.CitizenPortal.Services;
using Baladi.SharedContracts.Messages;
using Microsoft.Extensions.Options;

namespace Baladi.CitizenPortal.Messaging;

public sealed class PublicContentConsumer : ReliableConsumer<PublicContentPublished>
{
    public PublicContentConsumer(RabbitMqConnection connection, RabbitMqTopology topology,
        IOptions<RabbitMqOptions> options, IServiceScopeFactory scopeFactory,
        ILogger<PublicContentConsumer> logger)
        : base(connection, topology, options.Value, scopeFactory, logger,
            options.Value.CitizenContentQueue, options.Value.PublicContentRoutingKey)
    {
    }

    protected override Guid MessageId(PublicContentPublished message) => message.MessageId;
    protected override Guid ReportId(PublicContentPublished message) => message.ReportId;

    protected override async Task<string> ProcessAsync(PublicContentPublished message, IServiceProvider services,
        CancellationToken cancellationToken)
    {
        var apply = services.GetRequiredService<PublicContentApplyService>();
        await apply.ApplyAsync(message, cancellationToken);
        return "Applied";
    }
}