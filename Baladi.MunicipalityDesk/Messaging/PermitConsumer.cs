using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Baladi.SharedContracts.Permits;
using Baladi.MunicipalityDesk.Services;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
namespace Baladi.MunicipalityDesk.Messaging;
public sealed class PermitConsumer : ReliableConsumer<object>
{
    public PermitConsumer(RabbitMqConnection connection,RabbitMqTopology topology,IOptions<RabbitMqOptions> options,
        IServiceScopeFactory scopes,ILogger<PermitConsumer> logger)
        :base(connection,topology,options.Value,scopes,logger,PermitRoutes.MunicipalQueue,PermitRoutes.Submitted) { }
    protected override bool AcceptsRoutingKey(string key) => key==PermitRoutes.Submitted || key==PermitRoutes.Information;
    public async Task<string> DispatchMessageAsync(byte[] body,string key,IReadOnlyBasicProperties properties,IServiceProvider services,CancellationToken token=default)
    {
        if(key==PermitRoutes.Submitted)
        {
            var m=JsonSerializer.Deserialize<PermitRequestSubmitted>(body) ?? throw new ValidationException("Empty request.");
            ValidateEnvelope(properties,typeof(PermitRequestSubmitted),m.MessageId,m.AggregateId);
            return await services.GetRequiredService<MunicipalPermitService>().ReceiveAsync(m,token);
        }
        if(key==PermitRoutes.Information)
        {
            var m=JsonSerializer.Deserialize<PermitInformationSubmitted>(body) ?? throw new ValidationException("Empty information submission.");
            ValidateEnvelope(properties,typeof(PermitInformationSubmitted),m.MessageId,m.AggregateId);
            return await services.GetRequiredService<MunicipalPermitService>().ReceiveAsync(m,token);
        }
        throw new ValidationException("Unknown permit routing key.");
    }
    protected override Task<string> DispatchAsync(byte[] body,string key,IReadOnlyBasicProperties properties,IServiceProvider services,CancellationToken token)
        =>DispatchMessageAsync(body,key,properties,services,token);
    protected override Guid MessageId(object message)=>throw new NotSupportedException();
    protected override Guid ReportId(object message)=>throw new NotSupportedException();
    protected override Task<string> ProcessAsync(object message,IServiceProvider services,CancellationToken token)=>throw new NotSupportedException();
}
