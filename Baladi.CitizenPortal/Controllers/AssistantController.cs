using System.Security.Claims;
using System.Text;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Models;
using Baladi.CitizenPortal.Services;
using Baladi.SharedContracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Baladi.CitizenPortal.Controllers;

[Authorize]
public sealed class AssistantController : Controller
{
    private readonly CitizenDbContext _db;
    private readonly ICitizenAssistant _assistant;

    public AssistantController(CitizenDbContext db, ICitizenAssistant assistant)
    {
        _db = db;
        _assistant = assistant;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var turns = await _db.AssistantTurns.AsNoTracking().Where(item => item.UserId == userId)
            .OrderBy(item => item.CreatedAtUtc).Take(40).ToListAsync(cancellationToken);
        return View(turns);
    }

    [HttpGet]
    public IActionResult Ask() => RedirectToAction(nameof(Index));

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Ask(string question, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        if (string.IsNullOrWhiteSpace(question))
        {
            return RedirectToAction(nameof(Index));
        }

        var culture = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        var reply = await _assistant.ReplyAsync(userId, question.Trim(), culture, cancellationToken);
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