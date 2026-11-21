using Baladi.CitizenPortal.Data;
using Baladi.MunicipalityDesk.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using C = Baladi.CitizenPortal.Messaging;
using M = Baladi.MunicipalityDesk.Messaging;

// Real BackgroundServices, synthetic unreachable endpoints; no live credentials or data.
internal static class LifecycleChecks
{
    public static async Task RunAsync()
    {
        var citizen = new ServiceCollection();
        citizen.AddLogging(b => b.ClearProviders());
        citizen.AddSingleton<IHostEnvironment>(new TestEnvironment("Lifecycle.Citizen"));
        citizen.AddSingleton<IOptions<C.RabbitMqOptions>>(Options.Create(new C.RabbitMqOptions
        {
            HostName = "127.0.0.1", Port = 1, UserName = "synthetic", Password = "unused",
            VirtualHost = "/", ExchangeName = "unused", CitizenQueue = "unused.c",
            MunicipalityQueue = "unused.m", ReportCreatedRoutingKey = "unused.r", CaseStatusChangedRoutingKey = "unused.s"
        }));
        citizen.AddSingleton<C.RabbitMqConnection>();
        citizen.AddSingleton<C.RabbitMqTopology>();
        citizen.AddSingleton<C.IMessagePublisher, C.RabbitMqPublisher>();
        citizen.AddDbContext<CitizenDbContext>(o => o.UseSqlServer(
            "Server=tcp:127.0.0.1,1;Database=unused;Integrated Security=true;Connect Timeout=1;Encrypt=false"));
        await using (var services = citizen.BuildServiceProvider())
        {
            using var consumer = ActivatorUtilities.CreateInstance<C.CaseStatusChangedConsumer>(services);
            using var outbox = ActivatorUtilities.CreateInstance<C.OutboxPublisherService>(services);
            await CheckAsync("CitizenPortal", consumer, outbox);
        }

        var municipality = new ServiceCollection();
        municipality.AddLogging(b => b.ClearProviders());
        municipality.AddSingleton<IHostEnvironment>(new TestEnvironment("Lifecycle.Municipality"));
        municipality.AddSingleton<IOptions<M.RabbitMqOptions>>(Options.Create(new M.RabbitMqOptions
        {
            HostName = "127.0.0.1", Port = 1, UserName = "synthetic", Password = "unused",
            VirtualHost = "/", ExchangeName = "unused", CitizenQueue = "unused.c",
            MunicipalityQueue = "unused.m", ReportCreatedRoutingKey = "unused.r", CaseStatusChangedRoutingKey = "unused.s"
        }));
        municipality.AddSingleton<M.RabbitMqConnection>();
        municipality.AddSingleton<M.RabbitMqTopology>();
        municipality.AddSingleton<M.IMessagePublisher, M.RabbitMqPublisher>();
        municipality.AddDbContext<MunicipalityDbContext>(o => o.UseSqlServer(
            "Server=tcp:127.0.0.1,1;Database=unused;Integrated Security=true;Connect Timeout=1;Encrypt=false"));
        await using (var services = municipality.BuildServiceProvider())
        {
            using var consumer = ActivatorUtilities.CreateInstance<M.ReportCreatedConsumer>(services);
            using var outbox = ActivatorUtilities.CreateInstance<M.OutboxPublisherService>(services);
            await CheckAsync("MunicipalityDesk", consumer, outbox);
        }
        Console.WriteLine("PASS: both consumers and both dispatchers stopped through cancellation; no live data modified.");
    }

    private static async Task CheckAsync(string app, BackgroundService consumer, BackgroundService outbox)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            await consumer.StartAsync(deadline.Token);
            await outbox.StartAsync(deadline.Token);
            await Task.Delay(300, deadline.Token);
        }
        finally
        {
            await Task.WhenAll(consumer.StopAsync(deadline.Token), outbox.StopAsync(deadline.Token));
        }
        if (consumer.ExecuteTask is not { IsCompleted: true } || outbox.ExecuteTask is not { IsCompleted: true })
            throw new Exception(app + ": background task still running after StopAsync");
        Console.WriteLine("PASS: " + app + " consumer and outbox stop within 10 seconds with infrastructure unavailable");
    }
}
