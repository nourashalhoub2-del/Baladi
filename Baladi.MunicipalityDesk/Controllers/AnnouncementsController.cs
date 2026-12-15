using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Messaging;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Security;
using Baladi.MunicipalityDesk.Services;
using Baladi.MunicipalityDesk.ViewModels;
using Baladi.SharedContracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Baladi.MunicipalityDesk.Controllers;

[Authorize(Roles = RoleNames.StaffAreaRoles)]
public sealed class AnnouncementsController : Controller
{
    private readonly MunicipalityDbContext _db;
    private readonly RabbitMqOptions _options;

    public AnnouncementsController(MunicipalityDbContext db, IOptions<RabbitMqOptions> options)
    {
        _db = db;
        _options = options.Value;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var items = await _db.MunicipalAnnouncements.AsNoTracking()
            .OrderByDescending(item => item.UpdatedAtUtc)
            .ToListAsync(cancellationToken);
        return View(items);
    }

    [Authorize(Roles = RoleNames.Admin + "," + RoleNames.Manager)]
    [HttpGet]
    public IActionResult Create() => View("Edit", new AnnouncementForm());

    [Authorize(Roles = RoleNames.Admin + "," + RoleNames.Manager)]
    [HttpGet]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken)
    {
        var item = await _db.MunicipalAnnouncements.AsNoTracking()
            .FirstOrDefaultAsync(announcement => announcement.AnnouncementId == id, cancellationToken);
        if (item is null)
        {
            return NotFound();
        }

        return View(new AnnouncementForm
        {
            AnnouncementId = item.AnnouncementId,
            Kind = item.Kind,
            TitleEn = item.TitleEn,
            TitleAr = item.TitleAr,
            TitleFr = item.TitleFr,
            BodyEn = item.BodyEn,
            BodyAr = item.BodyAr,
            BodyFr = item.BodyFr,
            PublishEnglish = item.PublishEnglish,
            PublishArabic = item.PublishArabic,
            PublishFrench = item.PublishFrench,
            IsPublished = item.IsPublished
        });
    }

    [Authorize(Roles = RoleNames.Admin + "," + RoleNames.Manager)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(AnnouncementForm form, CancellationToken cancellationToken)
    {
        if (!AnnouncementKinds.All.Contains(form.Kind))
        {
            ModelState.AddModelError(nameof(form.Kind), "Choose a municipal announcement type.");
        }

        if (form.PublishArabic && string.IsNullOrWhiteSpace(form.TitleAr))
        {
            ModelState.AddModelError(nameof(form.TitleAr), "An Arabic title is required when Arabic publication is selected.");
        }

        if (form.PublishFrench && string.IsNullOrWhiteSpace(form.TitleFr))
        {
            ModelState.AddModelError(nameof(form.TitleFr), "A French title is required when French publication is selected.");
        }

        if (form.IsPublished && !form.PublishEnglish && !form.PublishArabic && !form.PublishFrench)
        {
            ModelState.AddModelError(nameof(form.PublishEnglish), "Choose at least one publication language.");
        }

        if (!ModelState.IsValid)
        {
            return View("Edit", form);
        }

        var item = form.AnnouncementId is null
            ? null
            : await _db.MunicipalAnnouncements.FirstOrDefaultAsync(
                announcement => announcement.AnnouncementId == form.AnnouncementId, cancellationToken);

        item ??= new MunicipalAnnouncement { AnnouncementId = Guid.NewGuid(), Version = 0 };
        if (_db.Entry(item).State == EntityState.Detached)
        {
            _db.MunicipalAnnouncements.Add(item);
        }

        item.Kind = form.Kind;
        item.TitleEn = form.TitleEn.Trim();
        item.TitleAr = form.TitleAr.Trim();
        item.TitleFr = form.TitleFr.Trim();
        item.BodyEn = form.BodyEn.Trim();
        item.BodyAr = form.BodyAr.Trim();
        item.BodyFr = form.BodyFr.Trim();
        item.PublishEnglish = form.PublishEnglish;
        item.PublishArabic = form.PublishArabic;
        item.PublishFrench = form.PublishFrench;
        item.IsPublished = form.IsPublished;
        item.Version += 1;
        item.UpdatedAtUtc = DateTimeOffset.UtcNow;
        _db.OutboxMessages.Add(PublicContentPublisher.AnnouncementMessage(item, _options.PublicContentRoutingKey));
        await _db.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Index));
    }
}