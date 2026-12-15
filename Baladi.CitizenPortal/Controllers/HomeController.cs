using System.Security.Claims;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Models;
using Baladi.CitizenPortal.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;

namespace Baladi.CitizenPortal.Controllers
{
    [AllowAnonymous]
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;
        private readonly IHomeLandingService _landingService;
        private readonly CitizenDbContext _db;

        public HomeController(ILogger<HomeController> logger, IHomeLandingService landingService, CitizenDbContext db)
        {
            _logger = logger;
            _landingService = landingService;
            _db = db;
        }

        [Authorize]
        public async Task<IActionResult> Dashboard(CancellationToken cancellationToken)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
            ViewBag.Complaints = await _db.Reports.AsNoTracking().Where(item => item.CitizenUserId == userId && item.Status != Baladi.SharedContracts.Enums.ReportStatus.Closed && item.Status != Baladi.SharedContracts.Enums.ReportStatus.Cancelled && item.Status != Baladi.SharedContracts.Enums.ReportStatus.Rejected && item.Status != Baladi.SharedContracts.Enums.ReportStatus.Resolved).OrderByDescending(item => item.CreatedAtUtc).Take(5).ToListAsync(cancellationToken);
            ViewBag.Applications = await _db.Applications.AsNoTracking().Where(item => item.CitizenUserId == userId && item.Status != "Completed" && item.Status != "Rejected").OrderByDescending(item => item.UpdatedAtUtc).Take(5).ToListAsync(cancellationToken);
            ViewBag.Appointments = await _db.Appointments.AsNoTracking().Where(item => item.CitizenUserId == userId && item.StartsAtUtc >= DateTimeOffset.UtcNow && (item.Status == "Requested" || item.Status == "Confirmed")).OrderBy(item => item.StartsAtUtc).Take(5).ToListAsync(cancellationToken);
            ViewBag.Payments = await _db.ServicePayments.AsNoTracking().Where(item => item.CitizenUserId == userId && item.Status == "Issued").ToListAsync(cancellationToken);
            ViewBag.RecentPayments = await _db.ServicePayments.AsNoTracking().Where(item => item.CitizenUserId == userId && item.Status != "Issued").OrderByDescending(item => item.CompletedAtUtc).Take(5).ToListAsync(cancellationToken);
            ViewBag.Announcements = await _db.PublicAnnouncements.AsNoTracking().Where(item => item.IsPublished).OrderByDescending(item => item.UpdatedAtUtc).Take(3).ToListAsync(cancellationToken);
            return View();
        }

        public async Task<IActionResult> Index(CancellationToken cancellationToken)
        {
            return View(await _landingService.GetLandingStatsAsync(cancellationToken));
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
