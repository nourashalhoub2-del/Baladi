using Baladi.SharedContracts.Permits;
using Baladi.CitizenPortal.Services;
using Microsoft.Extensions.Options;
namespace Baladi.CitizenPortal.Messaging;
public sealed class PermitConsumer : ReliableConsumer<PermitRequestChanged>
{
    public PermitConsumer(RabbitMqConnection connection,RabbitMqTopology topology,IOptions<RabbitMqOptions> options,
        IServiceScopeFactory scopes,ILogger<PermitConsumer> logger)
        :base(connection,topology,options.Value,scopes,logger,PermitRoutes.CitizenQueue,PermitRoutes.Changed) { }
    protected override Guid MessageId(PermitRequestChanged m)=>m.MessageId;
    protected override Guid ReportId(PermitRequestChanged m)=>m.AggregateId;
    protected override Task<string> ProcessAsync(PermitRequestChanged m,IServiceProvider services,CancellationToken token)
        =>services.GetRequiredService<CitizenPermitService>().ReceiveAsync(m,token);
}
