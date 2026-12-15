namespace Baladi.MunicipalityDesk.Models;

public class MunicipalService
{
    public Guid ServiceId { get; set; }
    public string NameEn { get; set; } = string.Empty;
    public string NameAr { get; set; } = string.Empty;
    public string NameFr { get; set; } = string.Empty;
    public string SummaryEn { get; set; } = string.Empty;
    public string SummaryAr { get; set; } = string.Empty;
    public string SummaryFr { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public bool RequiresAppointment { get; set; }
    public decimal? FeeAmount { get; set; }
    public string? FeeCurrency { get; set; }
    public int SortOrder { get; set; }
    public long Version { get; set; } = 1;
    public DateTimeOffset UpdatedAtUtc { get; set; }
}