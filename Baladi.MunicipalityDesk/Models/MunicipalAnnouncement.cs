namespace Baladi.MunicipalityDesk.Models;

public class MunicipalAnnouncement
{
    public Guid AnnouncementId { get; set; }
    public string Kind { get; set; } = "News";
    public string TitleEn { get; set; } = string.Empty;
    public string TitleAr { get; set; } = string.Empty;
    public string TitleFr { get; set; } = string.Empty;
    public string BodyEn { get; set; } = string.Empty;
    public string BodyAr { get; set; } = string.Empty;
    public string BodyFr { get; set; } = string.Empty;
    public bool PublishEnglish { get; set; } = true;
    public bool PublishArabic { get; set; }
    public bool PublishFrench { get; set; }
    public bool IsPublished { get; set; }
    public long Version { get; set; } = 1;
    public DateTimeOffset UpdatedAtUtc { get; set; }
}