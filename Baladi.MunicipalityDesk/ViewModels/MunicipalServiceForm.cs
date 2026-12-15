using System.ComponentModel.DataAnnotations;

namespace Baladi.MunicipalityDesk.ViewModels;

public sealed class MunicipalServiceForm
{
    public Guid? ServiceId { get; set; }

    [Required, StringLength(160)]
    public string NameEn { get; set; } = string.Empty;

    [Required, StringLength(160)]
    public string NameAr { get; set; } = string.Empty;

    [Required, StringLength(160)]
    public string NameFr { get; set; } = string.Empty;

    [Required, StringLength(1000)]
    public string SummaryEn { get; set; } = string.Empty;

    [Required, StringLength(1000)]
    public string SummaryAr { get; set; } = string.Empty;

    [Required, StringLength(1000)]
    public string SummaryFr { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public bool RequiresAppointment { get; set; }

    [Range(typeof(decimal), "0.01", "999999")]
    public decimal? FeeAmount { get; set; }

    [StringLength(3)]
    public string? FeeCurrency { get; set; }

    [Range(0, 999)]
    public int SortOrder { get; set; }
}