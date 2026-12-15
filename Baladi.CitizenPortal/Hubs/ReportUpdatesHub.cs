using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Baladi.CitizenPortal.Hubs;

[Authorize]
public sealed class ReportUpdatesHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var userId = Context.UserIdentifier;
        if (!string.IsNullOrWhiteSpace(userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, CitizenGroup(userId));
        }

        await base.OnConnectedAsync();
    }

    public static string CitizenGroup(string citizenUserId) => $"citizen:{citizenUserId}";
}