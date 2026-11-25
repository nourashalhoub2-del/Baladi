using Baladi.SharedContracts.Appointments;
using Baladi.CitizenPortal.Services;
using Microsoft.Extensions.Options;
namespace Baladi.CitizenPortal.Messaging;
public sealed class AppointmentConsumer : ReliableConsumer<AppointmentChanged>
{
    public AppointmentConsumer(RabbitMqConnection connection, RabbitMqTopology topology, IOptions<RabbitMqOptions> options,
        IServiceScopeFactory scopes, ILogger<AppointmentConsumer> logger)
        : base(connection, topology, options.Value, scopes, logger, AppointmentRoutes.CitizenQueue, AppointmentRoutes.Changed) { }
    protected override Guid MessageId(AppointmentChanged m) => m.MessageId;
    protected override Guid ReportId(AppointmentChanged m) => m.AggregateId;
    protected override Task<string> ProcessAsync(AppointmentChanged m,
        IServiceProvider services, CancellationToken token) => services.GetRequiredService<CitizenAppointmentService>().ReceiveAsync(m, token);
}
