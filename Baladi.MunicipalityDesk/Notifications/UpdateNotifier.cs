using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Baladi.MunicipalityDesk.Data;
namespace Baladi.MunicipalityDesk.Notifications;
public sealed class UpdateNotifier(IHubContext<UpdatesHub> hub)
{
    public async Task NotifyAsync(byte[] body, CancellationToken token)
    {
        await hub.Clients.All.SendAsync("StateChanged", cancellationToken: token);
    }
}
