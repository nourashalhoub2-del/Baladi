using System.Security.Claims;
using System.Text;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Services;
using Baladi.MunicipalityDesk.Security;
using Baladi.SharedContracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baladi.MunicipalityDesk.Controllers;

[Authorize(Roles = RoleNames.StaffAreaRoles)]
public sealed class AssistantController : Controller
{
    private readonly MunicipalityDbContext _db;
    private readonly IStaffAssistant _assistant;

    public AssistantController(MunicipalityDbContext db, IStaffAssistant assistant)
    {
        _db = db;
        _assistant = assistant;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        return View(await _db.AssistantTurns.AsNoTracking().Where(item => item.UserId == userId).OrderBy(item => item.CreatedAtUtc).Take(40).ToListAsync(cancellationToken));
    }

    [HttpGet]
    public IActionResult Ask() => RedirectToAction(nameof(Index));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Ask(string question, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        if (string.IsNullOrWhiteSpace(question)) return RedirectToAction(nameof(Index));
        var privileged = User.IsInRole(RoleNames.Admin) || User.IsInRole(RoleNames.Manager);
        var reply = await _assistant.ReplyAsync(userId, privileged, question.Trim(), cancellationToken);
        var now = DateTimeOffset.UtcNow;
        _db.AssistantTurns.Add(new AssistantTurn { TurnId = Guid.NewGuid(), UserId = userId, Role = "user", Text = question.Trim(), CreatedAtUtc = now });
        _db.AssistantTurns.Add(new AssistantTurn { TurnId = Guid.NewGuid(), UserId = userId, Role = reply.UsedExternalAi ? "assistant" : "fallback", Text = reply.Text, CreatedAtUtc = now.AddMilliseconds(1) });
        await _db.SaveChangesAsync(cancellationToken);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Clear(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        await _db.AssistantTurns.Where(item => item.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        return RedirectToAction(nameof(Index));
    }
}