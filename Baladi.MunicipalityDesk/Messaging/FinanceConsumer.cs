using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Baladi.MunicipalityDesk.Services;
using Baladi.SharedContracts.Finance;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
namespace Baladi.MunicipalityDesk.Messaging;
public sealed class FinanceConsumer : ReliableConsumer<object>
{
    public FinanceConsumer(RabbitMqConnection connection, RabbitMqTopology topology, IOptions<RabbitMqOptions> options,
        IServiceScopeFactory scopes, ILogger<FinanceConsumer> logger)
        : base(connection, topology, options.Value, scopes, logger, FinanceRoutes.MunicipalQueue, FinanceRoutes.Account) { }
    protected override bool AcceptsRoutingKey(string key) => key == FinanceRoutes.Account || key == FinanceRoutes.Payment;
    public async Task<string> DispatchMessageAsync(byte[] body, string key, IReadOnlyBasicProperties properties,
        IServiceProvider services, CancellationToken token = default)
    {
        if (key == FinanceRoutes.Account)
        {
            var m = JsonSerializer.Deserialize<BillingAccountPublished>(body) ?? throw new ValidationException("Empty account message.");
            ValidateEnvelope(properties, typeof(BillingAccountPublished), m.MessageId, m.AggregateId);
            return await services.GetRequiredService<MunicipalBillingService>().ReceiveAccountAsync(m, token);
        }
        if (key == FinanceRoutes.Payment)
        {
            var m = JsonSerializer.Deserialize<TaxPaymentSubmitted>(body) ?? throw new ValidationException("Empty payment message.");
            ValidateEnvelope(properties, typeof(TaxPaymentSubmitted), m.MessageId, m.AggregateId);
            return await services.GetRequiredService<MunicipalBillingService>().ReceivePaymentAsync(m, token);
        }
        throw new ValidationException("Unexpected finance routing key.");
    }
    protected override Task<string> DispatchAsync(byte[] body, string key, IReadOnlyBasicProperties properties,
        IServiceProvider services, CancellationToken token) => DispatchMessageAsync(body, key, properties, services, token);
    protected override Guid MessageId(object message) => throw new NotSupportedException();
    protected override Guid ReportId(object message) => throw new NotSupportedException();
    protected override Task<string> ProcessAsync(object message, IServiceProvider services, CancellationToken token) => throw new NotSupportedException();
}
