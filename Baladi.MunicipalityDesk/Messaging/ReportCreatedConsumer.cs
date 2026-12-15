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
        var created = await service.CreateFromReportAsync(message, cancellationToken);
        if (created)
        {
            var notifier = services.GetRequiredService<IStaffRealtimeNotifier>();
            var department = Baladi.SharedContracts.DepartmentCatalog.ResolveDepartment(message.Category);
            await notifier.NotifyNewCaseAsync(message.ReportId, message.CaseNumber, message.Category, department,
                cancellationToken);
            await notifier.NotifyDashboardRefreshAsync(cancellationToken);
        }

        return created ? "Created" : "Duplicate";
    }
}
