using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Models;
using Baladi.CitizenPortal.Services;
using Baladi.CitizenPortal.ViewModels;
using Baladi.SharedContracts.Permits;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace Baladi.CitizenPortal.Controllers;
[Authorize]
public sealed class PermitsController(CitizenDbContext db,CitizenPermitService permits):Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken token)
    {
        var owner=User.FindFirstValue(ClaimTypes.NameIdentifier); if(owner is null) return Challenge();
        return View(await db.PermitRequests.AsNoTracking().Where(x=>x.CitizenUserId==owner).OrderByDescending(x=>x.CreatedAtUtc).ToListAsync(token));
    }
    [HttpGet]
    public IActionResult Create()
    {
        var owner=User.FindFirstValue(ClaimTypes.NameIdentifier); if(owner is null) return Challenge();
        return View(new CreatePermitViewModel {SubmissionToken=permits.CreateToken(owner)});
    }
    [HttpPost,ValidateAntiForgeryToken,RequestSizeLimit(1024*1024),RequestFormLimits(MultipartBodyLengthLimit=1024*1024)]
    public async Task<IActionResult> Create(CreatePermitViewModel model,CancellationToken token)
    {
        var owner=User.FindFirstValue(ClaimTypes.NameIdentifier); if(owner is null) return Challenge();
        if(ModelState.IsValid)
        {
            try
            {
                var id=await permits.CreateAsync(owner,model,token);
                TempData["SuccessMessage"]="Request saved. Files and details will reach the municipality after synchronization.";
                return RedirectToAction(nameof(Details),new{id});
            }
            catch(KeyNotFoundException) {return Challenge();}
            catch(ValidationException ex) {ModelState.AddModelError("",ex.Message);}
            catch(DbUpdateException) {ModelState.AddModelError("","Could not save. Check your requests before retrying this form.");}
        }
        return View(model);
    }
    [HttpGet]
    public async Task<IActionResult> Details(Guid id,CancellationToken token)
    {
        var owner=User.FindFirstValue(ClaimTypes.NameIdentifier); if(owner is null) return Challenge();
        var item=await permits.OwnAsync(owner,id,token); if(item is null) return NotFound();
        return View(new PermitDetailsViewModel {Request=item,
            Submissions=await db.PermitSubmissions.AsNoTracking().Where(x=>x.RequestId==id).OrderBy(x=>x.CreatedAtUtc).ToListAsync(token),
            Attachments=await db.PermitAttachments.AsNoTracking().Where(x=>x.RequestId==id).Select(x=>new PermitAttachment
                {Id=x.Id,RequestId=x.RequestId,SubmissionId=x.SubmissionId,FileName=x.FileName,ContentType=x.ContentType,Sha256=x.Sha256}).ToListAsync(token)});
    }
    [HttpGet]
    public async Task<IActionResult> Information(Guid id,CancellationToken token)
    {
        var owner=User.FindFirstValue(ClaimTypes.NameIdentifier); if(owner is null) return Challenge();
        var item=await permits.OwnAsync(owner,id,token); if(item is null) return NotFound();
        if(item.Status!=PermitStatus.NeedsInformation || item.PendingSubmissionId.HasValue) return RedirectToAction(nameof(Details),new{id});
        return View(new PermitInformationViewModel {Request=item,ExpectedVersion=item.Version,SubmissionToken=permits.InformationToken(owner,id,item.Version)});
    }
    [HttpPost,ValidateAntiForgeryToken,RequestSizeLimit(1024*1024),RequestFormLimits(MultipartBodyLengthLimit=1024*1024)]
    public async Task<IActionResult> Information(Guid id,PermitInformationViewModel model,CancellationToken token)
    {
        var owner=User.FindFirstValue(ClaimTypes.NameIdentifier); if(owner is null) return Challenge();
        model.Request=await permits.OwnAsync(owner,id,token); if(model.Request is null) return NotFound();
        if(ModelState.IsValid)
        {
            try
            {
                await permits.ReplyAsync(owner,id,model,token);
                TempData["SuccessMessage"]="Reply saved. Your confirmed status changes only after municipality processing.";
                return RedirectToAction(nameof(Details),new{id});
            }
            catch(KeyNotFoundException) {return NotFound();}
            catch(ValidationException ex) {ModelState.AddModelError("",ex.Message);}
            catch(DbUpdateException) {ModelState.AddModelError("","Request changed or could not be saved. Refresh and review the latest status.");}
        }
        return View(model);
    }
    [HttpGet]
    public async Task<IActionResult> Download(Guid id,CancellationToken token)
    {
        var owner=User.FindFirstValue(ClaimTypes.NameIdentifier); if(owner is null) return Challenge();
        var file=await db.PermitAttachments.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id
            && db.PermitRequests.Any(r=>r.Id==x.RequestId && r.CitizenUserId==owner),token);
        if(file is null) return NotFound();
        var type=PermitRules.Detect(file.Content);
        Response.Headers["X-Content-Type-Options"]="nosniff"; Response.Headers.CacheControl="no-store";
        return File(file.Content,type,PermitRules.Name(file.FileName,type));
    }
}
