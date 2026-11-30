using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Baladi.MunicipalityDesk.Services;
using Baladi.SharedContracts.Messages;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Baladi.MunicipalityDesk.Messaging;

// One queue has one dispatcher. Queue bindings do not select competing consumers.
public sealed class MunicipalityEventsConsumer : ReliableConsumer<object>
{
    private readonly RabbitMqOptions _options;
    public MunicipalityEventsConsumer(RabbitMqConnection connection, RabbitMqTopology topology,
        IOptions<RabbitMqOptions> options, IServiceScopeFactory scopes, ILogger<MunicipalityEventsConsumer> logger)
        : base(connection, topology, options.Value, scopes, logger,
            options.Value.MunicipalityQueue, options.Value.ReportCreatedRoutingKey) => _options = options.Value;

    protected override bool AcceptsRoutingKey(string key) => key == _options.ReportCreatedRoutingKey
        || key == _options.ReportDetailsChangedRoutingKey || key == _options.ReportCancelledRoutingKey;

    public async Task<string> DispatchMessageAsync(byte[] body, string key, IReadOnlyBasicProperties properties,
        IServiceProvider services, CancellationToken token = default)
    {
        var service = services.GetRequiredService<ICaseService>();
        if (key == _options.ReportCreatedRoutingKey)
        {
            var m = Read<ReportCreated>(body);
            ValidateEnvelope(properties, typeof(ReportCreated), m.MessageId, m.ReportId);
            var created = await service.CreateFromReportAsync(m, token);
            if (created && services.GetService<IStaffRealtimeNotifier>() is { } notifier)
            {
                // A notification failure must not turn a committed case into a failed delivery.
                try
                {
                    await notifier.NotifyNewCaseAsync(m.ReportId, m.CaseNumber, m.Category,
                        Baladi.SharedContracts.DepartmentCatalog.ResolveDepartment(m.Category), token);
                    await notifier.NotifyDashboardRefreshAsync(token);
                }
                catch (Exception exception) when (!token.IsCancellationRequested)
                {
                    services.GetService<ILogger<MunicipalityEventsConsumer>>()?
                        .LogWarning(exception, "Case saved; live dashboard notification unavailable.");
                }
            }
            return created ? "Created" : "Duplicate";
        }
        if (key == _options.ReportDetailsChangedRoutingKey)
        {
            var m = Read<ReportDetailsChanged>(body);
            ValidateEnvelope(properties, typeof(ReportDetailsChanged), m.MessageId, m.ReportId);
            return await service.ApplyReportDetailsChangedAsync(m, token);
        }
        if (key == _options.ReportCancelledRoutingKey)
        {
            var m = Read<ReportCancelled>(body);
            ValidateEnvelope(properties, typeof(ReportCancelled), m.MessageId, m.ReportId);
            return await service.ApplyReportCancelledAsync(m, token);
        }
        throw new ValidationException("Unknown municipal routing key.");
    }

    private static T Read<T>(byte[] body) => JsonSerializer.Deserialize<T>(body)
        ?? throw new ValidationException("Message must not be null.");
    protected override Task<string> DispatchAsync(byte[] body, string key, IReadOnlyBasicProperties properties,
        IServiceProvider services, CancellationToken token) => DispatchMessageAsync(body, key, properties, services, token);
    protected override Guid MessageId(object message) => throw new NotSupportedException();
    protected override Guid ReportId(object message) => throw new NotSupportedException();
    protected override Task<string> ProcessAsync(object message, IServiceProvider services, CancellationToken token)
        => throw new NotSupportedException();
}
