using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
namespace Baladi.CitizenPortal.Notifications;
[Authorize]
public sealed class UpdatesHub : Hub { }
