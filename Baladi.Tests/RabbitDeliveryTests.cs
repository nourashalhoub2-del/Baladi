using System.Text;
using System.Text.Json;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Messaging;
using Baladi.MunicipalityDesk.Services;
using Baladi.SharedContracts.Messages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;

namespace Baladi.Tests;

public sealed class RabbitDeliveryTests
{
    public const string ProbeCitizen = "rabbit-probe-20261129";
    public static readonly Guid PaidId = Guid.Parse("a11a0000-0000-4000-8000-000000000001");
    public static readonly Guid DeclinedId = Guid.Parse("a11a0000-0000-4000-8000-000000000002");
    public static readonly Guid CancelledId = Guid.Parse("a11a0000-0000-4000-8000-000000000003");

    [Fact]
    public async Task Publish_verified_sandbox_outcomes_to_the_payment_queue()
    {
        var secretsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Microsoft", "UserSecrets", "baladi-municipalitydesk-development", "secrets.json");
        if (!File.Exists(secretsPath))
        {
            throw new InvalidOperationException("RabbitMQ credentials were not available, so this test did not run.");
        }

        using var secrets = JsonDocument.Parse(await File.ReadAllTextAsync(secretsPath));
        var userName = secrets.RootElement.GetProperty("RabbitMq:UserName").GetString();
        var password = secrets.RootElement.GetProperty("RabbitMq:Password").GetString();
        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException("RabbitMQ credentials were not available, so this test did not run.");
        }

        var factory = new ConnectionFactory
        {
            HostName = "localhost",
            Port = 5672,
            UserName = userName,
            Password = password,
            VirtualHost = "/",
            RequestedConnectionTimeout = TimeSpan.FromSeconds(10)
        };

        try
        {
            await using var connection = await factory.CreateConnectionAsync();
            var channelOptions = new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true);
            await using var channel = await connection.CreateChannelAsync(channelOptions);
            await channel.ExchangeDeclareAsync("baladi.events", ExchangeType.Topic, durable: true, autoDelete: false);
            await channel.QueueDeclareAsync("municipality.payments.queue", durable: true, exclusive: false, autoDelete: false);
            await channel.QueueBindAsync("municipality.payments.queue", "baladi.events", "citizen.payment.event");

            var paid = Event(PaidId, Guid.Parse("a11a0000-0000-4000-8000-000000000011"), "Paid", 1, 18m, PaymentCategories.MunicipalFee);
            await PublishAsync(channel, paid);
            await PublishAsync(channel, paid);
            await PublishAsync(channel, Event(DeclinedId, Guid.Parse("a11a0000-0000-4000-8000-000000000012"), "Declined", 1, 9m, PaymentCategories.Tax));
            await PublishAsync(channel, Event(CancelledId, Guid.Parse("a11a0000-0000-4000-8000-000000000013"), "Cancelled", 1, 4m, PaymentCategories.Water));
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("RabbitMQ was not reachable, so this test did not run. " + ex.GetType().Name);
        }

        var deskDirectory = Path.Combine(FindRoot(), "Baladi.MunicipalityDesk");
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddJsonFile(Path.Combine(deskDirectory, "appsettings.json"), optional: false);
        builder.Configuration.AddJsonFile(secretsPath, optional: false);
        builder.Services.AddOptions<RabbitMqOptions>()
            .Bind(builder.Configuration.GetSection(RabbitMqOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        builder.Services.AddSingleton<RabbitMqConnection>();
        builder.Services.AddSingleton<RabbitMqTopology>();
        builder.Services.AddDbContext<MunicipalityDbContext>(options =>
            options.UseSqlServer(builder.Configuration.GetConnectionString("MunicipalityConnection")));
        builder.Services.AddScoped<DeskOperationsService>();
        builder.Services.AddSingleton<IStaffRealtimeNotifier, NoOpStaffRealtimeNotifier>();
        builder.Services.AddHostedService<PaymentEventConsumer>();

        using var host = builder.Build();
        await host.StartAsync();
        try
        {
            await using var scope = host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MunicipalityDbContext>();
            try
            {
                var deadline = DateTime.UtcNow.AddSeconds(20);
                List<Baladi.MunicipalityDesk.Models.MunicipalPayment> rows = [];
                while (DateTime.UtcNow < deadline)
                {
                    rows = await db.Payments.AsNoTracking().Where(item => item.CitizenUserId == ProbeCitizen).ToListAsync();
                    if (rows.Count == 3)
                    {
                        break;
                    }

                    db.ChangeTracker.Clear();
                    await Task.Delay(500);
                }

                Assert.Equal(3, rows.Count);
                Assert.Equal("Paid", rows.Single(item => item.PaymentId == PaidId).Status);
                Assert.Equal(18m, rows.Single(item => item.PaymentId == PaidId).Amount);
                Assert.Equal("Declined", rows.Single(item => item.PaymentId == DeclinedId).Status);
                Assert.Equal("Cancelled", rows.Single(item => item.PaymentId == CancelledId).Status);
                Assert.Equal(18m, rows.Where(item => item.Status == "Paid").Sum(item => item.Amount));
            }
            finally
            {
                await db.Database.ExecuteSqlRawAsync("DELETE FROM MunicipalPayments WHERE CitizenUserId = {0}", ProbeCitizen);
            }
        }
        finally
        {
            await host.StopAsync();
        }
    }

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "Baladi.CitizenPortal"))) dir = dir.Parent;
        return dir?.FullName ?? Directory.GetCurrentDirectory();
    }

    private static async Task PublishAsync(IChannel channel, PaymentEvent payment)
    {
        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payment));
        var properties = new BasicProperties
        {
            MessageId = payment.MessageId.ToString(),
            CorrelationId = payment.ReportId.ToString(),
            ContentType = "application/json",
            ContentEncoding = "utf-8",
            Persistent = true,
            Type = nameof(PaymentEvent)
        };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await channel.BasicPublishAsync("baladi.events", "citizen.payment.event", mandatory: true, basicProperties: properties, body: body, cancellationToken: timeout.Token);
    }

    private static PaymentEvent Event(Guid paymentId, Guid messageId, string status, long version, decimal amount, string category) => new()
    {
        MessageId = messageId,
        ReportId = paymentId,
        EventName = PaymentEvent.NameForStatus(status),
        ContractVersion = PaymentEvent.CurrentContractVersion,
        Version = version,
        Category = category,
        ProviderMode = PaymentProviderModes.Sandbox,
        ProviderName = "Sandbox simulation",
        InvoiceNumber = "INV-PROBE",
        CitizenUserId = ProbeCitizen,
        ServiceName = "Probe",
        Description = "Sandbox probe. This is not a settled provider bill.",
        Amount = amount,
        Currency = "USD",
        Status = status,
        ProviderReference = "SANDBOX-PROBE",
        OccurredAtUtc = DateTimeOffset.UtcNow
    };
}
