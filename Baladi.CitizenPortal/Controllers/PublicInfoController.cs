using Baladi.CitizenPortal.Data;
using Baladi.SharedContracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baladi.CitizenPortal.Controllers;

[AllowAnonymous]
public sealed class PublicInfoController : Controller
{
    private readonly CitizenDbContext _db;

    public PublicInfoController(CitizenDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> Services(CancellationToken cancellationToken)
    {
        var services = await _db.PublicServices.AsNoTracking()
            .Where(item => item.IsActive)
            .OrderBy(item => item.SortOrder)
            .ToListAsync(cancellationToken);
        return View(services);
    }

    [HttpGet]
    public async Task<IActionResult> Announcements(CancellationToken cancellationToken)
    {
        var culture = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var published = await _db.PublicAnnouncements.AsNoTracking()
            .Where(item => item.IsPublished)
            .OrderByDescending(item => item.UpdatedAtUtc)
            .ToListAsync(cancellationToken);
        var items = published.Where(item =>
            AnnouncementLanguages.IsVisible(item.IsPublished, item.PublishEnglish, item.PublishArabic, item.PublishFrench, culture)).ToList();
        ViewBag.OtherLanguages = items.Count == 0
            ? published.SelectMany(item => AnnouncementLanguages.OtherPublishedLanguages(item.PublishEnglish, item.PublishArabic, item.PublishFrench, culture)).Distinct().ToList()
            : new List<string>();
        return View(items);
    }
}