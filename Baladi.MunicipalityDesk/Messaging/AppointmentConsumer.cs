using Baladi.SharedContracts.Appointments;
using Baladi.MunicipalityDesk.Services;
using Microsoft.Extensions.Options;
namespace Baladi.MunicipalityDesk.Messaging;
public sealed class AppointmentConsumer : ReliableConsumer<AppointmentRequested>
{
    public AppointmentConsumer(RabbitMqConnection connection, RabbitMqTopology topology, IOptions<RabbitMqOptions> options,
        IServiceScopeFactory scopes, ILogger<AppointmentConsumer> logger)
        : base(connection, topology, options.Value, scopes, logger, AppointmentRoutes.MunicipalQueue, AppointmentRoutes.Requested) { }
    protected override Guid MessageId(AppointmentRequested m) => m.MessageId;
    protected override Guid ReportId(AppointmentRequested m) => m.AggregateId;
    protected override Task<string> ProcessAsync(AppointmentRequested m,
        IServiceProvider services, CancellationToken token) => services.GetRequiredService<MunicipalAppointmentService>().ReceiveAsync(m, token);
}
