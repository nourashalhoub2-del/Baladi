using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.ViewModels;
using Baladi.SharedContracts.Permits;
using Microsoft.EntityFrameworkCore;
namespace Baladi.MunicipalityDesk.Services;
public sealed class MunicipalPermitService(MunicipalityDbContext db)
{
    public async Task<string> ReceiveAsync(PermitRequestSubmitted m,CancellationToken token=default)
    {
        PermitRules.Id(m.MessageId); PermitRules.Id(m.AggregateId); PermitRules.Time(m.CreatedAtUtc);
        PermitRules.Text(m.FullName,200); PermitRules.Text(m.Email,256); PermitRules.Text(m.Subject,200); PermitRules.Text(m.Details,2000);
        PermitRules.Files(m.Files,true);
        if(m.MessageId!=m.AggregateId || !Enum.IsDefined(m.Kind)) throw new ValidationException("Invalid initial request.");
        var old=await db.PermitRequests.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==m.AggregateId,token);
        if(old is not null)
        {
            var files=await db.PermitAttachments.AsNoTracking().Where(x=>x.SubmissionId==m.MessageId)
                .Select(x=>new {x.Id,x.FileName,x.ContentType,x.Sha256}).ToListAsync(token);
            if(old.Kind!=m.Kind || old.FullName!=m.FullName || old.Email!=m.Email || old.Subject!=m.Subject
                || old.Details!=m.Details || old.CreatedAtUtc!=m.CreatedAtUtc || files.Count!=m.Files.Length
                || m.Files.Any(f=>!files.Any(x=>x.Id==f.Id && x.FileName==f.FileName && x.ContentType==f.ContentType && x.Sha256==f.Sha256)))
                throw new ValidationException("Conflicting initial request.");
            return "Duplicate";
        }
        var now=DateTimeOffset.UtcNow;
        var item=new PermitRequest {Id=m.AggregateId,Reference="BAL-DOC-"+m.AggregateId.ToString("N"),Kind=m.Kind,
            FullName=m.FullName,Email=m.Email,Subject=m.Subject,Details=m.Details,CreatedAtUtc=m.CreatedAtUtc,
            Status=PermitStatus.Submitted,StaffNote="Request received. Awaiting municipal review.",Version=1,UpdatedAtUtc=now};
        db.PermitRequests.Add(item);
        db.PermitSubmissions.Add(new PermitSubmission {Id=m.MessageId,RequestId=item.Id,Note=m.Details,
            CreatedAtUtc=m.CreatedAtUtc,Outcome=SubmissionOutcome.Accepted,OutcomeReason="Initial request received."});
        AddFiles(item.Id,m.MessageId,m.Files);
        Queue(Snapshot(item,m.MessageId,m.MessageId,SubmissionOutcome.Accepted,"Initial request received."));
        await SaveIncomingAsync(token); return "Received";
    }
    public async Task<string> ReceiveAsync(PermitInformationSubmitted m,CancellationToken token=default)
    {
        PermitRules.Id(m.MessageId); PermitRules.Id(m.AggregateId); PermitRules.Text(m.Note,2000); PermitRules.Time(m.CreatedAtUtc); PermitRules.Files(m.Files,false);
        if(m.ExpectedVersion<1) throw new ValidationException("Invalid expected version.");
        var receipt=await db.PermitSubmissions.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==m.MessageId,token);
        if(receipt is not null)
        {
            if(receipt.RequestId!=m.AggregateId || receipt.Note!=m.Note || receipt.CreatedAtUtc!=m.CreatedAtUtc)
                throw new ValidationException("Conflicting submission identity.");
            return "Duplicate";
        }
        var item=await db.PermitRequests.SingleOrDefaultAsync(x=>x.Id==m.AggregateId,token)
            ?? throw new InvalidOperationException("Initial request not received; retry information.");
        if(item.Version==long.MaxValue) throw new ValidationException("Request version exhausted.");
        var accepted=item.Version==m.ExpectedVersion && item.Status==PermitStatus.NeedsInformation;
        var reason=accepted?"Additional information accepted.":"Request changed or no longer accepts information. Review the current decision before replying again.";
        if(accepted && await db.PermitAttachments.CountAsync(x=>x.RequestId==item.Id,token)+m.Files.Length>PermitRules.MaxFilesPerRequest)
        { accepted=false; reason="Attachment limit reached. Submit a new request if further files are needed."; }
        db.PermitSubmissions.Add(new PermitSubmission {Id=m.MessageId,RequestId=item.Id,Note=m.Note,CreatedAtUtc=m.CreatedAtUtc,
            Outcome=accepted?SubmissionOutcome.Accepted:SubmissionOutcome.Rejected,OutcomeReason=reason});
        if(accepted)
        {
            AddFiles(item.Id,m.MessageId,m.Files);
            item.Status=PermitStatus.UnderReview; item.StaffNote="Additional information received. Awaiting municipal review.";
        }
        item.Version++; item.UpdatedAtUtc=DateTimeOffset.UtcNow;
        Queue(Snapshot(item,m.MessageId,m.MessageId,accepted?SubmissionOutcome.Accepted:SubmissionOutcome.Rejected,reason));
        await SaveIncomingAsync(token); return accepted?"Accepted":"Rejected";
    }
    public async Task ReviewAsync(Guid id,ReviewPermitViewModel model,string actor,CancellationToken token=default)
    {
        Validator.ValidateObject(model,new ValidationContext(model),true);
        if(model.Status==PermitStatus.Submitted) throw new ValidationException("Select a review decision.");
        var item=await db.PermitRequests.SingleOrDefaultAsync(x=>x.Id==id,token) ?? throw new KeyNotFoundException();
        if(item.Version!=model.ExpectedVersion || item.Version==long.MaxValue) throw new DbUpdateConcurrencyException("Request changed. Reload before deciding.");
        if(PermitRules.Terminal(item.Status)) throw new ValidationException("Finalized requests cannot be changed.");
        item.Status=model.Status; item.StaffNote=model.Note.Trim(); item.Version++; item.UpdatedAtUtc=DateTimeOffset.UtcNow;
        db.PermitReviews.Add(new PermitReview {RequestId=id,Version=item.Version,Status=item.Status,ActorId=actor,
            Note=item.StaffNote,OccurredAtUtc=item.UpdatedAtUtc.Value});
        Queue(Snapshot(item,Guid.NewGuid()));
        await db.SaveChangesAsync(token);
    }
    private void AddFiles(Guid id,Guid submissionId,IEnumerable<PermitFile> files)
    {
        foreach(var f in files) db.PermitAttachments.Add(new PermitAttachment {Id=f.Id,RequestId=id,SubmissionId=submissionId,
            FileName=f.FileName,ContentType=f.ContentType,Content=f.Content,Sha256=f.Sha256});
    }
    private static PermitRequestChanged Snapshot(PermitRequest item,Guid messageId,Guid? submissionId=null,
        SubmissionOutcome? outcome=null,string? reason=null)
        => new(messageId,item.Id,item.Status,item.Version,item.StaffNote!,item.UpdatedAtUtc!.Value,submissionId,outcome,reason);
    private void Queue(PermitRequestChanged m) => db.OutboxMessages.Add(new OutboxMessage {MessageId=m.MessageId,
        MessageType=nameof(PermitRequestChanged),RoutingKey=PermitRoutes.Changed,Payload=JsonSerializer.Serialize(m),CreatedAtUtc=m.UpdatedAtUtc});
    private async Task SaveIncomingAsync(CancellationToken token)
    {
        try { await db.SaveChangesAsync(token); }
        catch(DbUpdateException ex) { throw new DbUpdateConcurrencyException("Retry permit processing against fresh state.",ex); }
    }
}
