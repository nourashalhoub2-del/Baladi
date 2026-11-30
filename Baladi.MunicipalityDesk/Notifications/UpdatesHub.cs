using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
namespace Baladi.MunicipalityDesk.Notifications;
[Authorize(Roles = "Admin,Manager,Staff")]
public sealed class UpdatesHub : Hub { }
