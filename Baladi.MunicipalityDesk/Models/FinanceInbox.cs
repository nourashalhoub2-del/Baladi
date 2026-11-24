namespace Baladi.MunicipalityDesk.Models;
public sealed class FinanceInbox
{
    public Guid MessageId { get; set; }
    public DateTimeOffset ProcessedAtUtc { get; set; }
}
