using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Services;
using Baladi.CitizenPortal.ViewModels;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Services;
using Baladi.MunicipalityDesk.ViewModels;
using Baladi.SharedContracts.Appointments;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

static class AppointmentChecks
{
    public static async Task Run(Action<bool, string> check)
    {
        async Task Reject(Func<Task> action, string label)
        {
            try { await action(); throw new Exception("Expected validation: " + label); }
            catch (ValidationException) { check(true, label); }
        }
        var citizenOptions = new DbContextOptionsBuilder<CitizenDbContext>().UseInMemoryDatabase("appointments-citizen-" + Guid.NewGuid()).Options;
        var municipalOptions = new DbContextOptionsBuilder<MunicipalityDbContext>().UseInMemoryDatabase("appointments-desk-" + Guid.NewGuid()).Options;
        await using var cdb = new CitizenDbContext(citizenOptions);
        await using var mdb = new MunicipalityDbContext(municipalOptions);
        var protection = new EphemeralDataProtectionProvider();
        var portal = new CitizenAppointmentService(cdb, protection);
        var desk = new MunicipalAppointmentService(mdb);
        cdb.Users.Add(new Baladi.CitizenPortal.Models.CitizenUser { Id = "owner", FullName = "Test citizen", Email = "test@example.test", UserName = "owner" });
        mdb.Users.Add(new Baladi.MunicipalityDesk.Models.StaffUser { Id = "employee", FullName = "Reception employee", UserName = "employee" });
        mdb.Users.Add(new Baladi.MunicipalityDesk.Models.StaffUser { Id = "roleless", FullName = "No staff role", UserName = "roleless" });
        mdb.Roles.Add(new IdentityRole("Staff") { Id = "staff-role" });
        mdb.UserRoles.Add(new IdentityUserRole<string> { UserId = "employee", RoleId = "staff-role" });
        await cdb.SaveChangesAsync(); await mdb.SaveChangesAsync();
        var time = AppointmentRules.DefaultSlot();
        async Task<Guid> Request(DateTime slot)
        {
            var form = new RequestAppointmentViewModel { SubmissionToken = portal.FormToken("owner"), Purpose = "Synthetic municipal visit", PreferredAtUtc = slot };
            var id = await portal.RequestAsync("owner", form);
            check(await portal.RequestAsync("owner", form) == id, "Appointment form replay returns same request");
            var message = JsonSerializer.Deserialize<AppointmentRequested>((await cdb.OutboxMessages.SingleAsync(x => x.MessageId == id)).Payload)!;
            check(await desk.ReceiveAsync(message) == "Received" && await desk.ReceiveAsync(message) == "Duplicate", "Request copied through contract and duplicate ignored");
            return id;
        }
        async Task<AppointmentChanged> Decision(Guid id, long version)
            => JsonSerializer.Deserialize<AppointmentChanged>((await mdb.OutboxMessages.ToListAsync())
                .Select(x => x.Payload).Single(x => { var v = JsonSerializer.Deserialize<AppointmentChanged>(x)!; return v.AggregateId == id && v.Version == version; }))!;
        var first = await Request(time);
        check(await portal.OwnAsync("other", first) is null, "Appointment ownership hides other citizen's request");
        await Reject(() => portal.RequestAsync("other", new RequestAppointmentViewModel { SubmissionToken = portal.FormToken("owner"), Purpose = "Test", PreferredAtUtc = time }),
            "Request token cannot be used by another account");
        await Reject(() => portal.RequestAsync("owner", new RequestAppointmentViewModel { SubmissionToken = "tampered", Purpose = "Test", PreferredAtUtc = time }),
            "Tampered appointment form rejected");
        await Reject(() => portal.RequestAsync("owner", new RequestAppointmentViewModel { SubmissionToken = portal.FormToken("owner"), Purpose = "Test", PreferredAtUtc = time.AddMinutes(5) }),
            "Non-aligned appointment slot rejected");
        await Reject(() => portal.RequestAsync("owner", new RequestAppointmentViewModel { SubmissionToken = portal.FormToken("owner"), Purpose = "Test", PreferredAtUtc = time.AddDays(-10) }),
            "Past preferred appointment rejected");
        var form = new DecideAppointmentViewModel { ExpectedVersion = 0, Decision = AppointmentDecision.Approve, AssignedStaffId = "roleless", Note = "Visit reception" };
        await Reject(() => desk.DecideAsync(first, form, "employee"), "Roleless appointment employee rejected");
        form.AssignedStaffId = "employee";
        await desk.DecideAsync(first, form, "employee");
        var approved = await Decision(first, 1);
        check(approved.AppointmentStatus == AppointmentStatus.Approved && approved.ScheduledAtUtc == AppointmentRules.Utc(time), "Approval reserves original preferred visit");
        check((await portal.OwnAsync("owner", first))!.Status == AppointmentStatus.Submitted, "Portal waits for authoritative appointment decision");
        check(await portal.ReceiveAsync(approved) == "Applied" && await portal.ReceiveAsync(approved) == "Duplicate", "Decision round trip and replay are idempotent");
        check((await portal.OwnAsync("owner", first))!.AssignedStaffName == "Reception employee", "Confirmed staff name reaches citizen");
        try { await desk.DecideAsync(first, form, "employee"); throw new Exception("Expected stale form rejection"); }
        catch (DbUpdateConcurrencyException) { check(true, "Stale appointment decision rejected"); }
        var second = await Request(time);
        await Reject(() => desk.DecideAsync(second, new DecideAppointmentViewModel { ExpectedVersion = 0, AssignedStaffId = "employee", Note = "Visit reception" }, "employee"),
            "Employee cannot reserve two appointments in one slot");
        await desk.DecideAsync(first, new DecideAppointmentViewModel { ExpectedVersion = 1, Decision = AppointmentDecision.Reschedule,
            AssignedStaffId = "employee", ScheduledAtUtc = time.AddMinutes(30), Note = "Please attend the later slot" }, "employee");
        var rescheduled = await Decision(first, 2); await portal.ReceiveAsync(rescheduled);
        check((await portal.OwnAsync("owner", first)) is { Status: AppointmentStatus.Rescheduled } a && a.ScheduledAtUtc == AppointmentRules.Utc(time.AddMinutes(30)),
            "Rescheduled time and instructions synchronize");
        check(await portal.ReceiveAsync(approved) == "Outdated", "Late approval cannot overwrite reschedule");
        await Reject(() => portal.ReceiveAsync(rescheduled with { DecisionNote = "Conflicting" }), "Conflicting same-version decision rejected");
        await desk.DecideAsync(second, new DecideAppointmentViewModel { ExpectedVersion = 0, AssignedStaffId = "employee", Note = "Original slot now available" }, "employee");
        check((await mdb.Appointments.AsNoTracking().SingleAsync(x => x.Id == second)).Status == AppointmentStatus.Approved, "Rescheduling releases original slot");
        await desk.DecideAsync(first, new DecideAppointmentViewModel { ExpectedVersion = 2, Decision = AppointmentDecision.Reject, Note = "Request cannot proceed" }, "employee");
        var rejected = await Decision(first, 3); await portal.ReceiveAsync(rejected);
        check((await portal.OwnAsync("owner", first)) is { Status: AppointmentStatus.Rejected, ScheduledAtUtc: null }, "Rejection clears the citizen's confirmed slot");
        check(!(await mdb.Appointments.AsNoTracking().SingleAsync(x => x.Id == first)).ReservesSlot, "Rejection releases staff reservation");
        await Reject(() => desk.DecideAsync(first, new DecideAppointmentViewModel { ExpectedVersion = 3, Decision = AppointmentDecision.Reschedule,
            AssignedStaffId = "employee", ScheduledAtUtc = time.AddHours(1), Note = "Try reopening" }, "employee"), "Rejected appointment cannot reopen");
        var original = JsonSerializer.Deserialize<AppointmentRequested>((await cdb.OutboxMessages.SingleAsync(x => x.MessageId == first)).Payload)!;
        check(await desk.ReceiveAsync(original) == "Duplicate" && (await mdb.Appointments.AsNoTracking().SingleAsync(x => x.Id == first)).Status == AppointmentStatus.Rejected,
            "Request redelivery after decisions does not reset progress");
        var old = original with { MessageId = Guid.NewGuid(), AggregateId = Guid.NewGuid(), CreatedAtUtc = DateTimeOffset.UtcNow.AddDays(-4), PreferredAtUtc = new DateTimeOffset(time.AddDays(-3), TimeSpan.Zero) };
        check(await desk.ReceiveAsync(old) == "Received", "Offline request delivered after visit time is retained for staff review");
        await Reject(() => desk.DecideAsync(old.AggregateId, new DecideAppointmentViewModel { ExpectedVersion = 0, AssignedStaffId = "employee", Note = "Approve past request" }, "employee"),
            "Expired preferred time must be rescheduled instead of approved");
        var index = mdb.Model.FindEntityType(typeof(Baladi.MunicipalityDesk.Models.MunicipalAppointment))!.GetIndexes()
            .Single(x => x.Properties.Any(p => p.Name == "ScheduledAtUtc"));
        check(index.IsUnique && index.GetFilter()!.Contains("ReservesSlot"), "SQL model enforces unique reserved employee/slot");
        var third = await Request(time.AddHours(2));
        await using var racingDb = new MunicipalityDbContext(municipalOptions);
        await racingDb.Appointments.SingleAsync(x => x.Id == third);
        var racingDesk = new MunicipalAppointmentService(racingDb);
        await desk.DecideAsync(third, new DecideAppointmentViewModel { ExpectedVersion = 0, AssignedStaffId = "employee", Note = "Approved" }, "employee");
        try
        {
            await racingDesk.DecideAsync(third, new DecideAppointmentViewModel { ExpectedVersion = 0, Decision = AppointmentDecision.Reject, Note = "Stale rejection" }, "employee");
            throw new Exception("Expected concurrent save rejection");
        }
        catch (DbUpdateConcurrencyException) { check(true, "Concurrent staff decisions cannot overwrite each other"); }
        var hubClients = System.Reflection.DispatchProxy.Create<Microsoft.AspNetCore.SignalR.IHubClients, AppointmentHubClientsProxy>();
        var captured = (AppointmentHubClientsProxy)(object)hubClients;
        var notifier = new Baladi.CitizenPortal.Notifications.UpdateNotifier(new AppointmentHubContext(hubClients), cdb);
        await notifier.NotifyAsync(JsonSerializer.SerializeToUtf8Bytes(rejected), default);
        check(captured.UserId == "owner", "Appointment live hint targets only the owning citizen");
        check(captured.Client.Method == "StateChanged" && captured.Client.ArgumentCount == 0,
            "Appointment live hint broadcasts no citizen or appointment details");
        var services = new ServiceCollection().AddSingleton(desk).BuildServiceProvider();
        using var consumer = new Baladi.MunicipalityDesk.Messaging.AppointmentConsumer(null!, null!,
            Options.Create(new Baladi.MunicipalityDesk.Messaging.RabbitMqOptions()), services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<Baladi.MunicipalityDesk.Messaging.AppointmentConsumer>.Instance);
        var dispatch = typeof(Baladi.MunicipalityDesk.Messaging.ReliableConsumer<AppointmentRequested>)
            .GetMethod("DispatchAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var result = (Task<string>)dispatch.Invoke(consumer, [JsonSerializer.SerializeToUtf8Bytes(original), AppointmentRoutes.Requested,
            new BasicProperties { Type = nameof(AppointmentRequested), CorrelationId = original.AggregateId.ToString() }, services, CancellationToken.None])!;
        check(await result == "Duplicate", "Appointment consumer dispatches typed request through validated envelope");
        await Reject(async () => await (Task<string>)dispatch.Invoke(consumer, [JsonSerializer.SerializeToUtf8Bytes(original), AppointmentRoutes.Requested,
            new BasicProperties { Type = nameof(AppointmentRequested), CorrelationId = Guid.NewGuid().ToString() }, services, CancellationToken.None])!,
            "Appointment consumer rejects mismatched request correlation");
    }
}

public class AppointmentHubClientsProxy : System.Reflection.DispatchProxy
{
    public string? UserId { get; private set; }
    public AppointmentClientCapture Client { get; } = new();
    protected override object? Invoke(System.Reflection.MethodInfo? method, object?[]? args)
    {
        if (method!.Name != "User") throw new Exception("Unexpected broadcast target: " + method.Name);
        UserId = (string)args![0]!; return Client;
    }
}
public sealed class AppointmentClientCapture : Microsoft.AspNetCore.SignalR.IClientProxy
{
    public string? Method { get; private set; }
    public int ArgumentCount { get; private set; }
    public Task SendCoreAsync(string method, object?[] args, CancellationToken token = default)
    { Method = method; ArgumentCount = args.Length; return Task.CompletedTask; }
}
public sealed class AppointmentHubContext(Microsoft.AspNetCore.SignalR.IHubClients clients)
    : Microsoft.AspNetCore.SignalR.IHubContext<Baladi.CitizenPortal.Notifications.UpdatesHub>
{
    public Microsoft.AspNetCore.SignalR.IHubClients Clients => clients;
    public Microsoft.AspNetCore.SignalR.IGroupManager Groups => throw new NotSupportedException();
}
