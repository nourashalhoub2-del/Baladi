using Baladi.MunicipalityDesk.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Baladi.MunicipalityDesk.Hubs;

[Authorize(Roles = RoleNames.StaffAreaRoles)]
public sealed class StaffCasesHub : Hub
{
    public const string StaffGroup = "staff:cases";

    public override async Task OnConnectedAsync()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, StaffGroup);
        await base.OnConnectedAsync();
    }
}