using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Baladi.CitizenPortal.Services;
using Baladi.MunicipalityDesk.Services;
using Baladi.SharedContracts.Enums;
using Baladi.SharedContracts.Messages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using C = Baladi.CitizenPortal.Messaging;
using M = Baladi.MunicipalityDesk.Messaging;

if (args.Contains("--lifecycle-only")) { await LifecycleChecks.RunAsync(); return; }
if (args.Contains("--outbox-only")) { await OutboxChecks.RunAsync(); return; }

var checks = new List<string>();
void Check(bool condition, string name)
{
    if (!condition) throw new Exception("FAIL: " + name);
    checks.Add(name);
    Console.WriteLine("PASS: " + name);
}
var root = new DirectoryInfo(Directory.GetCurrentDirectory());
while (root is not null && !File.Exists(Path.Combine(root.FullName, "Baladi.sln"))) root = root.Parent;
if (root is null) throw new InvalidOperationException("Run from the solution directory or a child directory.");
foreach (var file in new[] { "ConsumerFailurePolicy.cs", "ReliableConsumer.cs", "RabbitMqReliabilityTopology.cs" })
{
    var citizenSource = File.ReadAllText(Path.Combine(root.FullName, "Baladi.CitizenPortal/Messaging", file));
    var municipalSource = File.ReadAllText(Path.Combine(root.FullName, "Baladi.MunicipalityDesk/Messaging", file))
        .Replace("namespace Baladi.MunicipalityDesk.Messaging;", "namespace Baladi.CitizenPortal.Messaging;");
    Check(citizenSource.TrimEnd() == municipalSource.TrimEnd(), "Consistent implementation in both apps: " + file);
}
Check(C.ConsumerFailurePolicy.MaxRetries == 3 && M.ConsumerFailurePolicy.MaxRetries == 3, "Three retries after initial attempt");
Check(C.ConsumerFailurePolicy.IsPermanent(new JsonException()) && C.ConsumerFailurePolicy.IsPermanent(new ValidationException())
    && C.ConsumerFailurePolicy.IsPermanent(new KeyNotFoundException()), "Invalid/missing/conflicting messages are permanent");
Check(!C.ConsumerFailurePolicy.IsPermanent(new TimeoutException())
    && !C.ConsumerFailurePolicy.IsPermanent(new DbUpdateConcurrencyException()), "Timeout/concurrency failures are retryable");
var original = new BasicProperties { MessageId = Guid.NewGuid().ToString(), CorrelationId = Guid.NewGuid().ToString(),
    ContentType = "application/json", Expiration = "1", UserId = "synthetic-origin", Type = "ReportCreated",
    Headers = new Dictionary<string, object?> { ["custom"] = "retain" } };
var forwarded = C.ConsumerFailurePolicy.ForwardProperties(original, 1, "baladi.events", "report.created", new TimeoutException("PRIVATE_SQL_TEXT"), false);
Check(forwarded.MessageId == original.MessageId && forwarded.CorrelationId == original.CorrelationId
    && forwarded.Type == original.Type && forwarded.Persistent, "Forward preserves identifiers/type and makes delivery persistent");
Check(forwarded.Expiration is null && forwarded.UserId is null
    && forwarded.Headers!["x-baladi-original-expiration"]!.ToString() == "1"
    && forwarded.Headers["x-baladi-original-user-id"]!.ToString() == "synthetic-origin", "Forward cannot expire early and retains origin metadata");
Check(original.Headers!.Count == 1 && forwarded.Headers!["custom"]!.ToString() == "retain", "Original properties are not mutated and custom headers survive");
Check(!JsonSerializer.Serialize(forwarded.Headers).Contains("PRIVATE_SQL_TEXT"), "Diagnostics exclude raw exception content");
Check(C.ConsumerFailurePolicy.ReadRetryCount(forwarded, "test.retry.queue") == 1, "Application retry count survives forwarding");
var history = new BasicProperties { Headers = new Dictionary<string, object?> { ["x-death"] = new List<object>
{
    new Dictionary<string, object?> { ["queue"] = Encoding.UTF8.GetBytes("test.retry.queue"),
        ["reason"] = Encoding.UTF8.GetBytes("expired"), ["count"] = 3L }
} } };
Check(C.ConsumerFailurePolicy.ReadRetryCount(history, "test.retry.queue") == 3, "Broker retry history prevents a missing header resetting attempts");
try
{
    C.ConsumerFailurePolicy.ReadRetryCount(new BasicProperties { Headers = new Dictionary<string, object?> { [C.ConsumerFailurePolicy.RetryCountHeader] = "bad" } }, "q");
    throw new Exception("Invalid retry metadata accepted");
}
catch (ValidationException) { Check(true, "Invalid retry metadata is a permanent failure"); }
if (args.Contains("--policy-only")) { Console.WriteLine($"PASS: {checks.Count} policy checks; no RabbitMQ or SQL access."); return; }

using var overallTimeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
var token = overallTimeout.Token;
var run = DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmss") + "." + Guid.NewGuid().ToString("N")[..8];
var prefix = "baladi.verification.task7a." + run;
Console.WriteLine("Verification exchange and queue prefix: " + prefix);
var secretFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
    "Microsoft/UserSecrets/baladi-citizenportal-development/secrets.json");
using var secrets = JsonDocument.Parse(File.ReadAllText(secretFile));
var password = secrets.RootElement.GetProperty("RabbitMq:Password").GetString()!;
var co = new C.RabbitMqOptions { HostName = "localhost", Port = 5672, UserName = "baladi", Password = password,
    VirtualHost = "/", ExchangeName = prefix, MunicipalityQueue = prefix + ".cases.queue", CitizenQueue = prefix + ".updates.queue",
    ReportCreatedRoutingKey = "report.created", CaseStatusChangedRoutingKey = "case.status.changed" };
var mo = new M.RabbitMqOptions { HostName = co.HostName, Port = co.Port, UserName = co.UserName, Password = password,
    VirtualHost = co.VirtualHost, ExchangeName = co.ExchangeName, MunicipalityQueue = co.MunicipalityQueue,
    CitizenQueue = co.CitizenQueue, ReportCreatedRoutingKey = co.ReportCreatedRoutingKey, CaseStatusChangedRoutingKey = co.CaseStatusChangedRoutingKey };
var logs = new TestLogs();
var cases = new CaseState();
var reports = new ReportState();
var cs = new ServiceCollection();
cs.AddLogging(b => b.AddProvider(logs));
cs.AddSingleton<IHostEnvironment>(new TestEnvironment("Task7A.Verification.C." + run));
cs.AddSingleton<IOptions<C.RabbitMqOptions>>(Options.Create(co));
cs.AddSingleton<C.RabbitMqConnection>(); cs.AddSingleton<C.RabbitMqTopology>(); cs.AddSingleton(reports);
cs.AddScoped<Baladi.CitizenPortal.Repositories.IReportRepository, TestReportRepository>();
cs.AddScoped<IReportStatusService, ReportStatusService>();
var ms = new ServiceCollection();
ms.AddLogging(b => b.AddProvider(logs));
ms.AddSingleton<IHostEnvironment>(new TestEnvironment("Task7A.Verification.M." + run));
ms.AddSingleton<IOptions<M.RabbitMqOptions>>(Options.Create(mo));
ms.AddSingleton<M.RabbitMqConnection>(); ms.AddSingleton<M.RabbitMqTopology>(); ms.AddSingleton(cases);
ms.AddSingleton<M.IMessagePublisher, NoPublisher>();
ms.AddScoped<Baladi.MunicipalityDesk.Repositories.ICaseRepository, TestCaseRepository>();
ms.AddDbContext<Baladi.MunicipalityDesk.Data.MunicipalityDbContext>(o =>
    o.UseSqlServer("Server=unused;Database=unused;Integrated Security=true"));
ms.AddScoped<Baladi.MunicipalityDesk.Repositories.ICaseHistoryRepository,
    Baladi.MunicipalityDesk.Repositories.CaseHistoryRepository>();
ms.AddScoped<Baladi.MunicipalityDesk.Services.ICaseHistoryService,
    Baladi.MunicipalityDesk.Services.CaseHistoryService>();
ms.AddScoped<ICaseService, CaseService>();
await using var cp = cs.BuildServiceProvider();
await using var mp = ms.BuildServiceProvider();
var cc = ActivatorUtilities.CreateInstance<C.CaseStatusChangedConsumer>(cp);
var mc = ActivatorUtilities.CreateInstance<M.ReportCreatedConsumer>(mp);
var retained = new List<RetainedFailure>();
var expected = new Dictionary<string, byte[]>();
var retryRecoveries = new List<(FaultPlan Plan, Guid Id)>();
var exhausted = new List<(FaultPlan Plan, Guid Id, string MessageId)>();
try
{
    await cp.GetRequiredService<C.RabbitMqTopology>().InitializeAsync(token);
    await mp.GetRequiredService<M.RabbitMqTopology>().InitializeAsync(token);
    await cc.StartAsync(token); await mc.StartAsync(token);
    var connection = await cp.GetRequiredService<C.RabbitMqConnection>().GetConnectionAsync(token);
    await using var publish = await connection.CreateChannelAsync(new CreateChannelOptions(true, true), token);
    await using var inspect = await connection.CreateChannelAsync(cancellationToken: token);
    var dirs = new[]
    {
        new Direction("municipality", co.MunicipalityQueue, co.ReportCreatedRoutingKey, nameof(ReportCreated)),
        new Direction("citizen", co.CitizenQueue, co.CaseStatusChangedRoutingKey, nameof(CaseStatusChanged))
    };
    ReportCreated NewReport() => new() { MessageId = Guid.NewGuid(), ReportId = Guid.NewGuid(),
        CaseNumber = "BAL-7A-" + Guid.NewGuid().ToString("N")[..8], Category = "Other",
        Description = "SYNTHETIC_PRIVATE_COMPLAINT", Location = "Task 7A synthetic test location",
        CreatedAtUtc = DateTimeOffset.UtcNow.AddMinutes(-30) };
    CaseStatusChanged NewStatus(Guid? id = null, string? number = null, long version = 3,
        ReportStatus status = ReportStatus.InProgress, DateTimeOffset? timestamp = null) => new()
    {
        MessageId = Guid.NewGuid(), ReportId = id ?? Guid.NewGuid(), CaseNumber = number ?? "BAL-7A-" + Guid.NewGuid().ToString("N")[..8],
        Status = status, Version = version, UpdatedAtUtc = timestamp ?? DateTimeOffset.UtcNow
    };
    async Task Send(Direction dir, byte[] body, Guid messageId, Guid reportId, bool expectDlq = false, Action<BasicProperties>? change = null)
    {
        var props = new BasicProperties { MessageId = messageId.ToString(), CorrelationId = reportId.ToString(),
            Type = dir.Type, ContentType = "application/json", Persistent = true,
            Headers = new Dictionary<string, object?> { ["x-test-run"] = run } };
        change?.Invoke(props);
        if (expectDlq) expected.Add(props.MessageId, body);
        await publish.BasicPublishAsync(co.ExchangeName, dir.Key, true, props, body, token);
    }
    async Task SendReport(ReportCreated message, bool dead = false, Action<BasicProperties>? change = null) =>
        await Send(dirs[0], JsonSerializer.SerializeToUtf8Bytes(message), message.MessageId, message.ReportId, dead, change);
    async Task SendStatus(CaseStatusChanged message, bool dead = false, Action<BasicProperties>? change = null) =>
        await Send(dirs[1], JsonSerializer.SerializeToUtf8Bytes(message), message.MessageId, message.ReportId, dead, change);
    foreach (var dir in dirs)
    {
        await Send(dir, Encoding.UTF8.GetBytes("{Task7A malformed JSON"), Guid.NewGuid(), Guid.NewGuid(), true);
        await Send(dir, Encoding.UTF8.GetBytes("{}"), Guid.NewGuid(), Guid.NewGuid(), true);
    }
    var normalReport = NewReport(); await SendReport(normalReport);
    var normalStatus = NewStatus(); reports.Seed(normalStatus.ReportId, normalStatus.CaseNumber); await SendStatus(normalStatus);
    await WaitUntil(() => { lock (cases.Gate) return cases.Rows.ContainsKey(normalReport.ReportId); }, "report after malformed message", token);
    await WaitUntil(() => { lock (reports.Gate) return reports.Rows[normalStatus.ReportId].Version == 3; }, "status after malformed message", token);
    Check(true, "Both actual consumers process a valid event after malformed events");
    lock (cases.Gate) { cases.Rows[normalReport.ReportId].Status = ReportStatus.Resolved; cases.Rows[normalReport.ReportId].Version = 4; }
    await SendReport(normalReport);
    await SendReport(new ReportCreated { MessageId = Guid.NewGuid(), ReportId = normalReport.ReportId,
        CaseNumber = normalReport.CaseNumber, Category = normalReport.Category, Description = "Conflicting synthetic data",
        Location = normalReport.Location, CreatedAtUtc = normalReport.CreatedAtUtc }, true);
    await SendStatus(normalStatus); // exact duplicate
    await SendStatus(NewStatus(normalStatus.ReportId, normalStatus.CaseNumber, 1, ReportStatus.UnderReview,
        normalStatus.UpdatedAtUtc.AddSeconds(-1))); // older, valid event
    await SendStatus(NewStatus(normalStatus.ReportId, normalStatus.CaseNumber, 3, ReportStatus.Resolved,
        normalStatus.UpdatedAtUtc), true); // same-version conflict
    await SendStatus(NewStatus(), true); // unknown report
    foreach (var dir in dirs)
    {
        var id = Guid.NewGuid();
        if (dir.Name == "municipality")
        {
            var badEnvelope = NewReport();
            await SendReport(badEnvelope, true, p => p.CorrelationId = id.ToString());
            await SendReport(NewReport(), true, p => p.Headers![C.ConsumerFailurePolicy.RetryCountHeader] = "invalid");
            var recover = NewReport(); cases.Faults.FailuresBeforeSuccess[recover.ReportId] = 2;
            retryRecoveries.Add((cases.Faults, recover.ReportId)); await SendReport(recover);
            var fail = NewReport(); cases.Faults.FailuresBeforeSuccess[fail.ReportId] = int.MaxValue;
            exhausted.Add((cases.Faults, fail.ReportId, fail.MessageId.ToString())); await SendReport(fail, true);
        }
        else
        {
            var badEnvelope = NewStatus(); reports.Seed(badEnvelope.ReportId, badEnvelope.CaseNumber);
            await SendStatus(badEnvelope, true, p => p.CorrelationId = id.ToString());
            var badCounter = NewStatus(); reports.Seed(badCounter.ReportId, badCounter.CaseNumber);
            await SendStatus(badCounter, true, p => p.Headers![C.ConsumerFailurePolicy.RetryCountHeader] = "invalid");
            var recover = NewStatus(); reports.Seed(recover.ReportId, recover.CaseNumber);
            reports.Faults.FailuresBeforeSuccess[recover.ReportId] = 2;
            retryRecoveries.Add((reports.Faults, recover.ReportId)); await SendStatus(recover);
            var fail = NewStatus(); reports.Seed(fail.ReportId, fail.CaseNumber);
            reports.Faults.FailuresBeforeSuccess[fail.ReportId] = int.MaxValue;
            exhausted.Add((reports.Faults, fail.ReportId, fail.MessageId.ToString())); await SendStatus(fail, true);
        }
    }
    Console.WriteLine("Waiting for real broker TTL retries in both directions...");
    foreach (var item in exhausted) await WaitUntil(() => item.Plan.Attempts(item.Id) == 4, "initial plus three retries", token);
    foreach (var item in retryRecoveries) Check(item.Plan.Attempts(item.Id) == 3, "Temporary repository failure recovered on third processing attempt");
    foreach (var dir in dirs)
    {
        var expectedCount = dir.Name == "municipality" ? 6u : 7u;
        await WaitQueue(inspect, C.RabbitMqReliabilityTopology.DeadLetterQueue(dir.Queue), q => q.MessageCount == expectedCount, token);
        var held = new List<BasicGetResult>();
        for (var i = 0; i < expectedCount; i++)
        {
            var message = await inspect.BasicGetAsync(C.RabbitMqReliabilityTopology.DeadLetterQueue(dir.Queue), false, token)
                ?? throw new Exception("Missing expected DLQ message");
            held.Add(message);
            Check(expected.TryGetValue(message.BasicProperties.MessageId!, out var bytes) && message.Body.Span.SequenceEqual(bytes),
                "DLQ preserves exact payload and MessageId in " + dir.Name);
            Check(message.BasicProperties.Headers is { } h && C.ConsumerFailurePolicy.HeaderText(h["x-test-run"]) == run
                && C.ConsumerFailurePolicy.HeaderText(h["x-baladi-original-routing-key"]) == dir.Key
                && h.ContainsKey("x-baladi-failure-reason") && h.ContainsKey("x-baladi-failed-at-utc"), "DLQ preserves custom headers and safe diagnostics in " + dir.Name);
            var count = C.ConsumerFailurePolicy.ReadRetryCount(message.BasicProperties,
                C.RabbitMqReliabilityTopology.RetryQueue(dir.Queue, dir.Key));
            var exhaustedMessage = exhausted.Any(x => x.MessageId == message.BasicProperties.MessageId);
            Check(count == (exhaustedMessage ? 3 : 0), "DLQ retry count distinguishes permanent failure from exhaustion");
            retained.Add(new RetainedFailure(dir.Name, message.BasicProperties.MessageId!, message.BasicProperties.CorrelationId!, count,
                C.ConsumerFailurePolicy.HeaderText(message.BasicProperties.Headers!["x-baladi-failure-reason"])!));
        }
        // Diagnostic inspection only. Leave EVERY failed synthetic message in its DLQ.
        foreach (var message in held) await inspect.BasicNackAsync(message.DeliveryTag, false, true, token);
        await WaitQueue(inspect, dir.Queue, q => q.MessageCount == 0, token);
        await WaitQueue(inspect, C.RabbitMqReliabilityTopology.RetryQueue(dir.Queue, dir.Key), q => q.MessageCount == 0, token);
    }
    Check(cases.Rows[normalReport.ReportId].Version == 4 && cases.Rows[normalReport.ReportId].Status == ReportStatus.Resolved,
        "Duplicate/conflicting ReportCreated did not reset an existing case status");
    Check(reports.Rows[normalStatus.ReportId].Version == 3 && reports.Rows[normalStatus.ReportId].Status == ReportStatus.InProgress,
        "Duplicate/outdated/conflicting statuses did not overwrite newer citizen state");
    Check(logs.Lines.Any(x => x.Contains("Result: Duplicate")) && logs.Lines.Any(x => x.Contains("Result: Outdated")),
        "Duplicates and outdated messages are classified separately");

    // Test mandatory forwarding failure on isolated verification topology, never production bindings.
    var retryExchange = C.RabbitMqReliabilityTopology.RetryExchange(co.ExchangeName);
    var retryQueue = C.RabbitMqReliabilityTopology.RetryQueue(co.MunicipalityQueue, co.ReportCreatedRoutingKey);
    await inspect.QueueUnbindAsync(retryQueue, retryExchange, co.ReportCreatedRoutingKey, cancellationToken: token);
    var forwardFailure = NewReport(); cases.Faults.FailuresBeforeSuccess[forwardFailure.ReportId] = 2;
    try
    {
        await SendReport(forwardFailure);
        await WaitQueue(inspect, co.MunicipalityQueue, q => q.MessageCount == 1 && q.ConsumerCount == 0, token);
        var preserved = await inspect.BasicGetAsync(co.MunicipalityQueue, false, token) ?? throw new Exception("Original not retained");
        Check(preserved.BasicProperties.MessageId == forwardFailure.MessageId.ToString()
            && preserved.Body.Span.SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(forwardFailure)),
            "Unroutable retry forward leaves original payload/identifier safely in work queue");
        await inspect.BasicNackAsync(preserved.DeliveryTag, false, true, token);
        Check(mc.ExecuteTask is { IsCompleted: false }, "Forwarding failure does not terminate hosted consumer");
    }
    finally { await inspect.QueueBindAsync(retryQueue, retryExchange, co.ReportCreatedRoutingKey, cancellationToken: token); }
    await WaitUntil(() => { lock (cases.Gate) return cases.Rows.ContainsKey(forwardFailure.ReportId); }, "forwarding recovery", token);
    Check(true, "Consumer resumes safely after forwarding route is restored");

    // Close only this test connection at the broker to exercise real automatic connection recovery.
    using var http = new HttpClient { BaseAddress = new Uri("http://localhost:15672/") };
    http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("baladi:" + password)));
    using var connections = JsonDocument.Parse(await http.GetStringAsync("api/connections", token));
    var target = connections.RootElement.EnumerateArray().Single(x => x.GetProperty("client_properties")
        .TryGetProperty("connection_name", out var name) && name.GetString() == "Task7A.Verification.M." + run);
    var close = await http.DeleteAsync("api/connections/" + Uri.EscapeDataString(target.GetProperty("name").GetString()!), token);
    close.EnsureSuccessStatusCode();
    await WaitUntil(() => logs.Lines.Any(x => x.Contains("recovery succeeded", StringComparison.OrdinalIgnoreCase)), "connection recovery", token);
    await WaitQueue(inspect, co.MunicipalityQueue, q => q.ConsumerCount == 1, token);
    var afterRecovery = NewReport(); await SendReport(afterRecovery);
    await WaitUntil(() => { lock (cases.Gate) return cases.Rows.ContainsKey(afterRecovery.ReportId); }, "processing after connection recovery", token);
    Check(true, "Existing connection manager reconnects and consumer processes subsequent messages");
    Check(!logs.Lines.Any(x => x.Contains("SYNTHETIC_PRIVATE_COMPLAINT") || x.Contains(password)), "Consumer diagnostics contain no complaint bodies or credentials");
    Check(cc.ExecuteTask is { IsCompleted: false } && mc.ExecuteTask is { IsCompleted: false }, "Both consumer tasks remain operational after all poison messages");
}
finally
{
    using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    await cc.StopAsync(stop.Token); await mc.StopAsync(stop.Token);
    cc.Dispose(); mc.Dispose();
}
var outputDir = Path.Combine(root.FullName, "verification/Task7A");
await File.WriteAllTextAsync(Path.Combine(outputDir, "broker-results.json"), JsonSerializer.Serialize(new
{
    VerificationExchange = prefix, Checks = checks, RetainedSyntheticFailures = retained,
    RetryDelayMilliseconds = C.ConsumerFailurePolicy.RetryDelayMilliseconds,
    MaximumRetriesAfterInitial = C.ConsumerFailurePolicy.MaxRetries, SqlDatabasesModified = false,
    ConsumersStopped = true, QueuesDeletedOrPurged = false
}, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"PASS: {checks.Count} checks. Consumers stopped. Synthetic DLQs retained under {prefix}.");

static async Task WaitUntil(Func<bool> condition, string description, CancellationToken token)
{
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
    timeout.CancelAfter(TimeSpan.FromSeconds(45));
    try { while (!condition()) await Task.Delay(100, timeout.Token); }
    catch (OperationCanceledException) { throw new TimeoutException("Waiting for " + description); }
}
static async Task WaitQueue(IChannel channel, string queue, Func<QueueDeclareOk, bool> condition, CancellationToken token)
{
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
    timeout.CancelAfter(TimeSpan.FromSeconds(45));
    try
    {
        while (!condition(await channel.QueueDeclarePassiveAsync(queue, timeout.Token))) await Task.Delay(100, timeout.Token);
    }
    catch (OperationCanceledException) { throw new TimeoutException("Waiting for queue condition: " + queue); }
}
sealed record Direction(string Name, string Queue, string Key, string Type);
sealed record RetainedFailure(string Direction, string MessageId, string ReportId, int RetryCount, string Reason);
sealed class TestEnvironment(string name) : IHostEnvironment
{
    public string EnvironmentName { get; set; } = "Development";
    public string ApplicationName { get; set; } = name;
    public string ContentRootPath { get; set; } = Directory.GetCurrentDirectory();
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
sealed class NoPublisher : M.IMessagePublisher
{
    public Task PublishStoredAsync(Guid id, string type, string key, string payload, CancellationToken ct = default)
        => throw new InvalidOperationException("No publications expected.");
    public Task PublishAsync<T>(T message, string key, CancellationToken ct = default) where T : class
        => throw new InvalidOperationException("No status publications should occur in report-created verification.");
}
sealed class TestLogs : ILoggerProvider
{
    public ConcurrentQueue<string> Lines { get; } = new();
    public ILogger CreateLogger(string categoryName) => new Logger(Lines);
    public void Dispose() { }
    private sealed class Logger(ConcurrentQueue<string> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> format)
            => lines.Enqueue(format(state, error));
    }
}
