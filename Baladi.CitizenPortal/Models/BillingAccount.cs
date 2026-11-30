namespace Baladi.CitizenPortal.Models;
public sealed class BillingAccount
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string CitizenUserId { get; set; } = "";
}
