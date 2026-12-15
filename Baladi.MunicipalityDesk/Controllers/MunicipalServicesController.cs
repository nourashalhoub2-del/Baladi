using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Messaging;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Security;
using Baladi.MunicipalityDesk.Services;
using Baladi.MunicipalityDesk.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Baladi.MunicipalityDesk.Controllers;

[Authorize(Roles = RoleNames.StaffAreaRoles)]
public sealed class MunicipalServicesController : Controller
{
    private readonly MunicipalityDbContext _db;
    private readonly RabbitMqOptions _options;

    public MunicipalServicesController(MunicipalityDbContext db, IOptions<RabbitMqOptions> options)
    {
        _db = db;
        _options = options.Value;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var services = await _db.MunicipalServices.AsNoTracking()
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.NameEn)
            .ToListAsync(cancellationToken);
        return View(services);
    }

    [Authorize(Roles = RoleNames.Admin + "," + RoleNames.Manager)]
    [HttpGet]
    public IActionResult Create() => View("Edit", new MunicipalServiceForm());

    [Authorize(Roles = RoleNames.Admin + "," + RoleNames.Manager)]
    [HttpGet]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken)
    {
        var service = await _db.MunicipalServices.AsNoTracking()
            .FirstOrDefaultAsync(item => item.ServiceId == id, cancellationToken);
        if (service is null)
        {
            return NotFound();
        }

        return View(new MunicipalServiceForm
        {
            ServiceId = service.ServiceId,
            NameEn = service.NameEn,
            NameAr = service.NameAr,
            NameFr = service.NameFr,
            SummaryEn = service.SummaryEn,
            SummaryAr = service.SummaryAr,
            SummaryFr = service.SummaryFr,
            IsActive = service.IsActive,
            RequiresAppointment = service.RequiresAppointment,
            FeeAmount = service.FeeAmount,
            FeeCurrency = service.FeeCurrency,
            SortOrder = service.SortOrder
        });
    }

    [Authorize(Roles = RoleNames.Admin + "," + RoleNames.Manager)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(MunicipalServiceForm form, CancellationToken cancellationToken)
    {
        if (form.FeeAmount is null)
        {
            form.FeeCurrency = null;
        }
        else if (string.IsNullOrWhiteSpace(form.FeeCurrency))
        {
            ModelState.AddModelError(nameof(form.FeeCurrency), "Enter a currency when a fee is configured.");
        }

        if (!ModelState.IsValid)
        {
            return View("Edit", form);
        }

        var service = form.ServiceId is null
            ? null
            : await _db.MunicipalServices.FirstOrDefaultAsync(item => item.ServiceId == form.ServiceId, cancellationToken);

        service ??= new MunicipalService { ServiceId = Guid.NewGuid(), Version = 0 };
        if (_db.Entry(service).State == EntityState.Detached)
        {
            _db.MunicipalServices.Add(service);
        }

        service.NameEn = form.NameEn.Trim();
        service.NameAr = form.NameAr.Trim();
        service.NameFr = form.NameFr.Trim();
        service.SummaryEn = form.SummaryEn.Trim();
        service.SummaryAr = form.SummaryAr.Trim();
        service.SummaryFr = form.SummaryFr.Trim();
        service.IsActive = form.IsActive;
        service.RequiresAppointment = form.RequiresAppointment;
        service.FeeAmount = form.FeeAmount;
        service.FeeCurrency = string.IsNullOrWhiteSpace(form.FeeCurrency) ? null : form.FeeCurrency.Trim().ToUpperInvariant();
        service.SortOrder = form.SortOrder;
        service.Version += 1;
        service.UpdatedAtUtc = DateTimeOffset.UtcNow;
        _db.OutboxMessages.Add(PublicContentPublisher.ServiceMessage(service, _options.PublicContentRoutingKey));
        await _db.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Index));
    }
}