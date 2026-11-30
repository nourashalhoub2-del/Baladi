using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Security;
using Baladi.MunicipalityDesk.Services;
using Baladi.MunicipalityDesk.ViewModels;
using Baladi.SharedContracts.Permits;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace Baladi.MunicipalityDesk.Controllers;
[Authorize(Roles=RoleNames.StaffAreaRoles)]
public sealed class PermitsController(MunicipalityDbContext db,MunicipalPermitService permits):Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken token,PermitStatus? status=null)
    {
        var query=db.PermitRequests.AsNoTracking(); if(status.HasValue) query=query.Where(x=>x.Status==status.Value);
        return View(await query.OrderByDescending(x=>x.CreatedAtUtc).ToListAsync(token));
    }
    [HttpGet]
    public async Task<IActionResult> Details(Guid id,CancellationToken token)
    {
        var item=await db.PermitRequests.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,token); if(item is null) return NotFound();
        return View(new PermitDetailsViewModel {Request=item,
            Submissions=await db.PermitSubmissions.AsNoTracking().Where(x=>x.RequestId==id).OrderBy(x=>x.CreatedAtUtc).ToListAsync(token),
            Attachments=await db.PermitAttachments.AsNoTracking().Where(x=>x.RequestId==id).Select(x=>new PermitAttachment
                {Id=x.Id,RequestId=x.RequestId,SubmissionId=x.SubmissionId,FileName=x.FileName,ContentType=x.ContentType,Sha256=x.Sha256}).ToListAsync(token),
            Reviews=await db.PermitReviews.AsNoTracking().Where(x=>x.RequestId==id).OrderBy(x=>x.Version).ToListAsync(token)});
    }
    [HttpGet]
    public async Task<IActionResult> Review(Guid id,CancellationToken token)
    {
        var item=await db.PermitRequests.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,token); if(item is null) return NotFound();
        if(PermitRules.Terminal(item.Status)) return RedirectToAction(nameof(Details),new{id});
        return View(new ReviewPermitViewModel {Request=item,ExpectedVersion=item.Version,Status=item.Status==PermitStatus.Submitted?PermitStatus.UnderReview:item.Status});
    }
    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> Review(Guid id,ReviewPermitViewModel model,CancellationToken token)
    {
        var actor=User.FindFirstValue(ClaimTypes.NameIdentifier); if(actor is null) return Challenge();
        if(ModelState.IsValid)
        {
            try
            {
                await permits.ReviewAsync(id,model,actor,token);
                TempData["SuccessMessage"]="Decision saved. Citizen synchronization is pending.";
                return RedirectToAction(nameof(Details),new{id});
            }
            catch(KeyNotFoundException) {return NotFound();}
            catch(ValidationException ex) {ModelState.AddModelError("",ex.Message);}
            catch(DbUpdateException) {ModelState.AddModelError("","Request changed or saving failed. Reload and review the latest information before deciding.");}
        }
        model.Request=await db.PermitRequests.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,token);
        return model.Request is null?NotFound():View(model);
    }
    [HttpGet]
    public async Task<IActionResult> Download(Guid id,CancellationToken token)
    {
        var file=await db.PermitAttachments.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,token); if(file is null) return NotFound();
        var type=PermitRules.Detect(file.Content);
        Response.Headers["X-Content-Type-Options"]="nosniff"; Response.Headers.CacheControl="no-store";
        return File(file.Content,type,PermitRules.Name(file.FileName,type));
    }
}
