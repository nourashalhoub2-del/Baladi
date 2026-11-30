using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Models;
using Baladi.CitizenPortal.ViewModels;
using Baladi.SharedContracts.Permits;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
namespace Baladi.CitizenPortal.Services;
public sealed class CitizenPermitService(CitizenDbContext db, IDataProtectionProvider protection)
{
    private readonly IDataProtector _create = protection.CreateProtector("Baladi.PermitCreate.v1");
    private readonly IDataProtector _info = protection.CreateProtector("Baladi.PermitInformation.v1");
    public string CreateToken(string owner) => _create.Protect(JsonSerializer.Serialize(new[] {owner, Guid.NewGuid().ToString()}));
    public string InformationToken(string owner, Guid requestId, long version) => _info.Protect(JsonSerializer.Serialize(new[]
        {owner, requestId.ToString(), version.ToString(CultureInfo.InvariantCulture), Guid.NewGuid().ToString()}));
    private static string[] Decode(IDataProtector protector, string value)
    {
        try { return JsonSerializer.Deserialize<string[]>(protector.Unprotect(value)) ?? throw new FormatException(); }
        catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException)
        { throw new ValidationException("Invalid form. Open a new request or reply form."); }
    }
    public Task<PermitRequest?> OwnAsync(string owner, Guid id, CancellationToken token = default)
        => db.PermitRequests.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.CitizenUserId == owner, token);
    public async Task<Guid> CreateAsync(string owner, CreatePermitViewModel model, CancellationToken token = default)
    {
        Validator.ValidateObject(model,new ValidationContext(model),true);
        var parts=Decode(_create,model.SubmissionToken);
        if (parts.Length != 2 || parts[0] != owner || !Guid.TryParse(parts[1],out var id)) throw new ValidationException("Invalid request form.");
        PermitRules.Id(id);
        var existing=await db.PermitRequests.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,token);
        if (existing is not null)
        { if (existing.CitizenUserId != owner) throw new ValidationException("Invalid owner."); return id; }
        var user=await db.Users.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==owner,token) ?? throw new KeyNotFoundException();
        PermitRules.Text(user.FullName,200); PermitRules.Text(user.Email,256);
        var files=await PermitUploadReader.ReadAsync(model.Files,true,token); var now=DateTimeOffset.UtcNow;
        var item=new PermitRequest { Id=id, Reference="BAL-DOC-"+id.ToString("N"),Kind=model.Kind,FullName=user.FullName,
            Email=user.Email!,Subject=model.Subject.Trim(),Details=model.Details.Trim(),CitizenUserId=owner,CreatedAtUtc=now,PendingSubmissionId=id };
        db.PermitRequests.Add(item);
        db.PermitSubmissions.Add(new PermitSubmission {Id=id,RequestId=id,Note=item.Details,CreatedAtUtc=now});
        AddFiles(id,id,files);
        var m=new PermitRequestSubmitted(id,id,item.FullName,item.Email,item.Kind,item.Subject,item.Details,now,files);
        Queue(id,nameof(PermitRequestSubmitted),PermitRoutes.Submitted,m,now);
        await db.SaveChangesAsync(token); return id;
    }
    public async Task ReplyAsync(string owner, Guid id, PermitInformationViewModel model, CancellationToken token=default)
    {
        Validator.ValidateObject(model,new ValidationContext(model),true);
        var parts=Decode(_info,model.SubmissionToken);
        if(parts.Length!=4 || parts[0]!=owner || !Guid.TryParse(parts[1],out var formId) || formId!=id
            || !long.TryParse(parts[2],NumberStyles.Integer,CultureInfo.InvariantCulture,out var version) || version!=model.ExpectedVersion
            || !Guid.TryParse(parts[3],out var submissionId)) throw new ValidationException("Invalid reply form.");
        PermitRules.Id(submissionId);
        var owned=await OwnAsync(owner,id,token) ?? throw new KeyNotFoundException();
        if(await db.PermitSubmissions.AnyAsync(x=>x.Id==submissionId && x.RequestId==id,token)) return;
        var item=await db.PermitRequests.SingleAsync(x=>x.Id==owned.Id,token);
        if(item.Status!=PermitStatus.NeedsInformation || item.Version!=version || item.PendingSubmissionId.HasValue)
            throw new ValidationException("This request changed or a reply is pending. Refresh before replying.");
        var files=await PermitUploadReader.ReadAsync(model.Files,false,token);
        if(await db.PermitAttachments.CountAsync(x=>x.RequestId==id,token)+files.Length>PermitRules.MaxFilesPerRequest)
            throw new ValidationException("Request attachment limit reached (20 files). You can send a text reply or submit a new request.");
        var now=DateTimeOffset.UtcNow;
        db.PermitSubmissions.Add(new PermitSubmission {Id=submissionId,RequestId=id,Note=model.Note.Trim(),CreatedAtUtc=now});
        AddFiles(id,submissionId,files); item.PendingSubmissionId=submissionId; item.LocalRevision++;
        var m=new PermitInformationSubmitted(submissionId,id,version,model.Note.Trim(),now,files);
        Queue(submissionId,nameof(PermitInformationSubmitted),PermitRoutes.Information,m,now);
        await db.SaveChangesAsync(token);
    }
    public async Task<string> ReceiveAsync(PermitRequestChanged m,CancellationToken token=default)
    {
        PermitRules.Id(m.MessageId); PermitRules.Id(m.AggregateId); PermitRules.Text(m.StaffNote,1000); PermitRules.Time(m.UpdatedAtUtc);
        if(m.Version<1 || !Enum.IsDefined(m.PermitStatus) || m.SubmissionId.HasValue!=m.SubmissionOutcome.HasValue
            || (m.SubmissionOutcome is {} outcome && (!Enum.IsDefined(outcome) || outcome==SubmissionOutcome.Pending))
            || m.SubmissionReason?.Length>500) throw new ValidationException("Invalid request update.");
        var item=await db.PermitRequests.SingleOrDefaultAsync(x=>x.Id==m.AggregateId,token)
            ?? throw new InvalidOperationException("Document request missing; retry update.");
        if(m.UpdatedAtUtc<item.CreatedAtUtc) throw new ValidationException("Update precedes request.");
        if(m.Version==item.Version && (item.Status!=m.PermitStatus || item.StaffNote!=m.StaffNote || item.UpdatedAtUtc!=m.UpdatedAtUtc))
            throw new ValidationException("Conflicting request version.");
        if(m.Version>item.Version)
        {
            if(PermitRules.Terminal(item.Status) && item.Status!=m.PermitStatus) throw new ValidationException("Finalized request cannot reopen.");
            item.Status=m.PermitStatus; item.StaffNote=m.StaffNote; item.Version=m.Version; item.UpdatedAtUtc=m.UpdatedAtUtc;
        }
        if(m.SubmissionId is {} submissionId)
        {
            PermitRules.Id(submissionId);
            var submission=await db.PermitSubmissions.SingleOrDefaultAsync(x=>x.Id==submissionId && x.RequestId==item.Id,token)
                ?? throw new InvalidOperationException("Submission missing; retry receipt.");
            if(submission.Outcome!=SubmissionOutcome.Pending && (submission.Outcome!=m.SubmissionOutcome || submission.OutcomeReason!=m.SubmissionReason))
                throw new ValidationException("Conflicting submission outcome.");
            submission.Outcome=m.SubmissionOutcome!.Value; submission.OutcomeReason=m.SubmissionReason;
            if(item.PendingSubmissionId==submissionId) item.PendingSubmissionId=null;
        }
        if(!db.ChangeTracker.HasChanges()) return "DuplicateOrOutdated";
        item.LocalRevision++;
        try { await db.SaveChangesAsync(token); }
        catch(DbUpdateException ex) { throw new DbUpdateConcurrencyException("Retry request snapshot with fresh state.",ex); }
        return "Applied";
    }
    private void AddFiles(Guid id,Guid submissionId,IEnumerable<PermitFile> files)
    {
        foreach(var f in files) db.PermitAttachments.Add(new PermitAttachment {Id=f.Id,RequestId=id,SubmissionId=submissionId,
            FileName=f.FileName,ContentType=f.ContentType,Content=f.Content,Sha256=f.Sha256});
    }
    private void Queue<T>(Guid id,string type,string route,T message,DateTimeOffset now)
        => db.OutboxMessages.Add(new OutboxMessage {MessageId=id,MessageType=type,RoutingKey=route,Payload=JsonSerializer.Serialize(message),CreatedAtUtc=now});
}
