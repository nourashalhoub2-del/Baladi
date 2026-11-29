using System.ComponentModel.DataAnnotations;

namespace Baladi.MunicipalityDesk.ViewModels;

public sealed class AnnouncementForm
{
    public Guid? AnnouncementId { get; set; }

    [Required, StringLength(40)]
    public string Kind { get; set; } = "News";

    [Required, StringLength(200)]
    public string TitleEn { get; set; } = string.Empty;

    [StringLength(200)]
    public string TitleAr { get; set; } = string.Empty;

    [StringLength(200)]
    public string TitleFr { get; set; } = string.Empty;

    [Required, StringLength(4000)]
    public string BodyEn { get; set; } = string.Empty;

    [StringLength(4000)]
    public string BodyAr { get; set; } = string.Empty;

    [StringLength(4000)]
    public string BodyFr { get; set; } = string.Empty;

    public bool PublishEnglish { get; set; } = true;
    public bool PublishArabic { get; set; }
    public bool PublishFrench { get; set; }
    public bool IsPublished { get; set; } = true;
}