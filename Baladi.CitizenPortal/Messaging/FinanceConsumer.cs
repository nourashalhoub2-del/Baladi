using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Baladi.CitizenPortal.Services;
using Baladi.SharedContracts.Finance;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
namespace Baladi.CitizenPortal.Messaging;
public sealed class FinanceConsumer : ReliableConsumer<object>
{
    public FinanceConsumer(RabbitMqConnection connection, RabbitMqTopology topology, IOptions<RabbitMqOptions> options,
        IServiceScopeFactory scopes, ILogger<FinanceConsumer> logger)
        : base(connection, topology, options.Value, scopes, logger, FinanceRoutes.CitizenQueue, FinanceRoutes.Charge) { }
    protected override bool AcceptsRoutingKey(string key) => key == FinanceRoutes.Charge;
    public async Task<string> DispatchMessageAsync(byte[] body, string key, IReadOnlyBasicProperties properties,
        IServiceProvider services, CancellationToken token = default)
    {
        if (key == FinanceRoutes.Charge)
        {
            var m = JsonSerializer.Deserialize<TaxChargeChanged>(body) ?? throw new ValidationException("Empty charge message.");
            ValidateEnvelope(properties, typeof(TaxChargeChanged), m.MessageId, m.AggregateId);
            return await services.GetRequiredService<CitizenBillingService>().ReceiveChargeAsync(m, token);
        }
        throw new ValidationException("Unexpected finance routing key.");
    }
    protected override Task<string> DispatchAsync(byte[] body, string key, IReadOnlyBasicProperties properties,
        IServiceProvider services, CancellationToken token) => DispatchMessageAsync(body, key, properties, services, token);
    protected override Guid MessageId(object message) => throw new NotSupportedException();
    protected override Guid ReportId(object message) => throw new NotSupportedException();
    protected override Task<string> ProcessAsync(object message, IServiceProvider services, CancellationToken token) => throw new NotSupportedException();
}
