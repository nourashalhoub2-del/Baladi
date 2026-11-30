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
