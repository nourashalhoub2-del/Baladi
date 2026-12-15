using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.ViewModels;
using Baladi.SharedContracts;
using Baladi.SharedContracts.Enums;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace Baladi.CitizenPortal.Services;

public sealed class HomeLandingService : IHomeLandingService
{
    private readonly CitizenDbContext _db;

    public HomeLandingService(CitizenDbContext db) => _db = db;

    public async Task<HomeLandingViewModel> GetLandingStatsAsync(CancellationToken cancellationToken = default)
    {
        var total = await _db.Reports.AsNoTracking().CountAsync(cancellationToken);
        var resolved = await _db.Reports.AsNoTracking().CountAsync(
            report => report.Status == ReportStatus.Resolved || report.Status == ReportStatus.Closed,
            cancellationToken);
        var active = await _db.Reports.AsNoTracking().CountAsync(
            report => report.Status != ReportStatus.Resolved
                      && report.Status != ReportStatus.Closed
                      && report.Status != ReportStatus.Rejected
                      && report.Status != ReportStatus.Cancelled,
            cancellationToken);
        var citizens = await _db.Users.AsNoTracking().CountAsync(cancellationToken);

        var topCategories = await _db.Reports.AsNoTracking()
            .GroupBy(report => report.Category)
            .Select(group => new CategoryStatItem { Name = group.Key, Count = group.Count() })
            .OrderByDescending(item => item.Count)
            .Take(6)
            .ToListAsync(cancellationToken);

        var culture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var services = await _db.PublicServices.AsNoTracking()
            .Where(item => item.IsActive)
            .OrderBy(item => item.SortOrder)
            .Take(6)
            .ToListAsync(cancellationToken);
        var published = await _db.PublicAnnouncements.AsNoTracking()
            .Where(item => item.IsPublished)
            .OrderByDescending(item => item.UpdatedAtUtc)
            .Take(12)
            .ToListAsync(cancellationToken);
        var announcements = published
            .Where(item => AnnouncementLanguages.IsVisible(item.IsPublished, item.PublishEnglish, item.PublishArabic, item.PublishFrench, culture))
            .Take(3)
            .ToList();
        var otherLanguages = published
            .SelectMany(item => AnnouncementLanguages.OtherPublishedLanguages(item.PublishEnglish, item.PublishArabic, item.PublishFrench, culture))
            .Distinct()
            .ToList();

        return new HomeLandingViewModel
        {
            TotalComplaints = total,
            ResolvedCount = resolved,
            ActiveCount = active,
            RegisteredCitizens = citizens,
            TopCategories = topCategories,
            Services = services,
            Announcements = announcements,
            AnnouncementsInOtherLanguages = announcements.Count == 0 ? otherLanguages : []
        };
    }
}