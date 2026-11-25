using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Baladi.CitizenPortal.Data;
namespace Baladi.CitizenPortal.Notifications;
public sealed class UpdateNotifier(IHubContext<UpdatesHub> hub, CitizenDbContext db)
{
    public async Task NotifyAsync(byte[] body, CancellationToken token)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        string? owner;
        if (root.TryGetProperty("ReportId", out var report))
        {
            var id = report.GetGuid();
            owner = await db.Reports.Where(x => x.ReportId == id).Select(x => x.CitizenUserId).SingleOrDefaultAsync(token);
        }
        else if (root.TryGetProperty("AggregateId", out var aggregate))
        {
            var id = aggregate.GetGuid();
            if (root.TryGetProperty("PermitStatus", out _))
                owner = await db.PermitRequests.Where(x => x.Id == id).Select(x => x.CitizenUserId).SingleOrDefaultAsync(token);
            else if (root.TryGetProperty("AppointmentStatus", out _))
                owner = await db.Appointments.Where(x => x.Id == id).Select(x => x.CitizenUserId).SingleOrDefaultAsync(token);
            else owner = await (from charge in db.TaxCharges join account in db.BillingAccounts
                on charge.BillingAccountId equals account.Id where charge.Id == id
                select account.CitizenUserId).SingleOrDefaultAsync(token);
        }
        else return;
        if (owner is not null) await hub.Clients.User(owner).SendAsync("StateChanged", cancellationToken: token);
    }
}
