using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Services;
using Baladi.CitizenPortal.ViewModels;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Services;
using Baladi.MunicipalityDesk.ViewModels;
using Baladi.SharedContracts.Permits;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

static class PermitChecks
{
    public static async Task Run(Action<bool,string> check)
    {
        async Task Reject(Func<Task> action,string label)
        {
            try {await action();throw new Exception("Expected validation: "+label);}
            catch(ValidationException) {check(true,label);}
        }
        var pdf=Encoding.ASCII.GetBytes("%PDF-1.4\nSynthetic test content, not a rendered PDF.\n%%EOF");
        var png=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=");
        IFormFile Upload(byte[] bytes,string name="../../sample.html") => new FormFile(new MemoryStream(bytes),0,bytes.Length,"Files",name)
            {Headers=new HeaderDictionary(),ContentType="text/html"};
        check(PermitRules.Detect(pdf)=="application/pdf" && PermitRules.Detect(png)=="image/png","Supporting formats detected from bytes, not filename/MIME");
        check(PermitRules.Name("../../sample.exe","application/pdf")=="sample.pdf","Supporting filename strips traversal and replaces extension");
        await Reject(()=>PermitUploadReader.ReadAsync([Upload("<html>bad</html>"u8.ToArray(),"fake.pdf")],true,default),"Disguised HTML upload rejected");
        await Reject(()=>PermitUploadReader.ReadAsync([Upload(new byte[PermitRules.MaxFileBytes+1])],true,default),"Oversized supporting file rejected");
        await Reject(()=>PermitUploadReader.ReadAsync([new MisreportedPermitFile()],true,default),"Actual upload stream length is bounded despite false size metadata");
        await Reject(()=>PermitUploadReader.ReadAsync([Upload(pdf),Upload(pdf),Upload(pdf)],true,default),"Too many files in one submission rejected");
        await Reject(()=>PermitUploadReader.ReadAsync([],true,default),"Initial request requires supporting document");
        var large=Encoding.ASCII.GetBytes("%PDF-1.4\n"+new string('x',PermitRules.MaxFileBytes-15)+"\n%%EOF");
        var maxFiles=await PermitUploadReader.ReadAsync([Upload(large),Upload(large)],true,default);
        check(Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(new PermitRequestSubmitted(Guid.NewGuid(),Guid.NewGuid(),"Citizen","test@example.test",
            PermitKind.OtherDocument,"Test","Details",DateTimeOffset.UtcNow,maxFiles)))<1024*1024,"Two maximum-size files fit the existing consumer message limit");
        await Reject(()=>Task.Run(()=>PermitRules.Files([maxFiles[0] with {Sha256="bad"}],true)),"Tampered attachment hash rejected");

        var co=new DbContextOptionsBuilder<CitizenDbContext>().UseInMemoryDatabase("permit-citizen-"+Guid.NewGuid()).Options;
        var mo=new DbContextOptionsBuilder<MunicipalityDbContext>().UseInMemoryDatabase("permit-desk-"+Guid.NewGuid()).Options;
        await using var cdb=new CitizenDbContext(co); await using var mdb=new MunicipalityDbContext(mo);
        cdb.Users.Add(new Baladi.CitizenPortal.Models.CitizenUser {Id="owner",UserName="owner",FullName="Test citizen",Email="test@example.test"});
        await cdb.SaveChangesAsync(); var protection=new EphemeralDataProtectionProvider();
        var portal=new CitizenPermitService(cdb,protection); var desk=new MunicipalPermitService(mdb);
        async Task<(Guid Id,PermitRequestSubmitted Message)> Create()
        {
            var form=new CreatePermitViewModel {SubmissionToken=portal.CreateToken("owner"),Kind=PermitKind.BuildingPermit,
                Subject="Synthetic demo permit",Details="Review sample supporting document",Files=[Upload(pdf)]};
            var id=await portal.CreateAsync("owner",form);
            check(await portal.CreateAsync("owner",form)==id,"Initial permit form replay returns the same request");
            var message=JsonSerializer.Deserialize<PermitRequestSubmitted>((await cdb.OutboxMessages.SingleAsync(x=>x.MessageId==id)).Payload)!;
            check(await desk.ReceiveAsync(message)=="Received","Permit request and files copied through message contract");
            return(id,message);
        }
        async Task<PermitRequestChanged> Snapshot(Guid id,long version)
            =>(await mdb.OutboxMessages.Where(x=>x.MessageType==nameof(PermitRequestChanged)).ToListAsync())
                .Select(x=>JsonSerializer.Deserialize<PermitRequestChanged>(x.Payload)!).Single(x=>x.AggregateId==id && x.Version==version);
        var first=await Create();
        check(await portal.OwnAsync("other",first.Id) is null,"Other citizen cannot read permit request");
        await Reject(()=>portal.CreateAsync("other",new CreatePermitViewModel {SubmissionToken=portal.CreateToken("owner"),Subject="Test",Details="Test",Files=[Upload(pdf)]}),
            "Permit form token cannot be used by another citizen");
        check(await desk.ReceiveAsync(first.Message)=="Duplicate" && await mdb.PermitAttachments.CountAsync()==1,"Permit redelivery does not duplicate supporting files");
        check((await mdb.PermitAttachments.SingleAsync()).Content.SequenceEqual(pdf),"Municipality holds its own copy of supporting file bytes");
        var attachment=await cdb.PermitAttachments.SingleAsync();
        var controller=new Baladi.CitizenPortal.Controllers.PermitsController(cdb,portal)
            {ControllerContext=new ControllerContext {HttpContext=new DefaultHttpContext()}};
        controller.HttpContext.User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,"other")],"test"));
        check(await controller.Download(attachment.Id,default) is NotFoundResult,"Attachment download rejects another citizen");
        controller.HttpContext.User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,"owner")],"test"));
        check(await controller.Download(attachment.Id,default) is FileContentResult f && f.ContentType=="application/pdf"
            && f.FileDownloadName=="sample.pdf","Owned file downloads as attachment with canonical name/type");
        check(controller.Response.Headers["X-Content-Type-Options"]=="nosniff" && controller.Response.Headers.CacheControl=="no-store",
            "Private attachment response disables sniffing and caching");
        var ack=await Snapshot(first.Id,1);
        await desk.ReviewAsync(first.Id,new ReviewPermitViewModel {ExpectedVersion=1,Status=PermitStatus.NeedsInformation,Note="Please provide a sample clarification."},"staff");
        await portal.ReceiveAsync(await Snapshot(first.Id,2));
        await portal.ReceiveAsync(ack);
        check((await portal.OwnAsync("owner",first.Id)) is {Status:PermitStatus.NeedsInformation,Version:2,PendingSubmissionId:null},
            "Late initial receipt clears pending flag without overwriting newer review");
        var reply=new PermitInformationViewModel {ExpectedVersion=2,SubmissionToken=portal.InformationToken("owner",first.Id,2),Note="Sample clarification",Files=[Upload(png,"photo.exe")]};
        await Reject(()=>portal.ReplyAsync("owner",first.Id,new PermitInformationViewModel {ExpectedVersion=3,SubmissionToken=reply.SubmissionToken,Note="Tampered version"}),
            "Reply token binds the expected request version");
        await portal.ReplyAsync("owner",first.Id,reply); await portal.ReplyAsync("owner",first.Id,reply);
        var info=JsonSerializer.Deserialize<PermitInformationSubmitted>((await cdb.OutboxMessages.SingleAsync(x=>x.MessageType==nameof(PermitInformationSubmitted))).Payload)!;
        check((await portal.OwnAsync("owner",first.Id)) is {Status:PermitStatus.NeedsInformation,Version:2}
            && await cdb.PermitAttachments.CountAsync()==2,"Reply remains pending and double-submit does not duplicate files");
        await Reject(()=>portal.ReplyAsync("owner",first.Id,new PermitInformationViewModel {ExpectedVersion=2,SubmissionToken=portal.InformationToken("owner",first.Id,2),Note="Another reply"}),
            "A second reply is blocked while confirmation is pending");
        check(await desk.ReceiveAsync(info)=="Accepted" && await desk.ReceiveAsync(info)=="Duplicate","Additional information accepted once by municipality");
        check(await mdb.PermitAttachments.CountAsync()==2,"Accepted supplementary file is stored in municipal database");
        try {await desk.ReviewAsync(first.Id,new ReviewPermitViewModel {ExpectedVersion=2,Status=PermitStatus.Rejected,Note="Stale form"},"staff");throw new Exception("Expected stale review rejection");}
        catch(DbUpdateConcurrencyException) {check(true,"Stale staff review cannot overwrite newly received information");}
        await desk.ReviewAsync(first.Id,new ReviewPermitViewModel {ExpectedVersion=3,Status=PermitStatus.Approved,Note="Approved for demo."},"staff");
        var approved=await Snapshot(first.Id,4); await portal.ReceiveAsync(approved);
        await portal.ReceiveAsync(await Snapshot(first.Id,3));
        check((await portal.OwnAsync("owner",first.Id)) is {Status:PermitStatus.Approved,Version:4,PendingSubmissionId:null},
            "Late information receipt clears pending while preserving final approval");
        check((await cdb.PermitSubmissions.SingleAsync(x=>x.Id==info.MessageId)).Outcome==SubmissionOutcome.Accepted,"Citizen sees supplementary submission acceptance");
        check(await portal.ReceiveAsync(approved)=="DuplicateOrOutdated","Duplicate permit decision is harmless");
        await Reject(()=>portal.ReceiveAsync(approved with {StaffNote="Conflicting same version"}),"Conflicting same-version permit update rejected");
        await Reject(()=>desk.ReviewAsync(first.Id,new ReviewPermitViewModel {ExpectedVersion=4,Status=PermitStatus.UnderReview,Note="Reopen"},"staff"),
            "Final permit approval cannot reopen");
        check(await desk.ReceiveAsync(first.Message)=="Duplicate" && (await mdb.PermitRequests.AsNoTracking().SingleAsync(x=>x.Id==first.Id)).Status==PermitStatus.Approved,
            "Initial request replay after review never resets progress");
        check(await mdb.PermitReviews.CountAsync(x=>x.RequestId==first.Id)==2,"Staff decisions have durable review history");

        var second=await Create(); await portal.ReceiveAsync(await Snapshot(second.Id,1));
        await desk.ReviewAsync(second.Id,new ReviewPermitViewModel {ExpectedVersion=1,Status=PermitStatus.NeedsInformation,Note="Need another sample"},"staff");
        await portal.ReceiveAsync(await Snapshot(second.Id,2));
        await portal.ReplyAsync("owner",second.Id,new PermitInformationViewModel {ExpectedVersion=2,SubmissionToken=portal.InformationToken("owner",second.Id,2),Note="Racing clarification",Files=[Upload(png)]});
        var racing=JsonSerializer.Deserialize<PermitInformationSubmitted>((await cdb.OutboxMessages
            .Where(x=>x.MessageType==nameof(PermitInformationSubmitted)).ToListAsync()).Single(x=>JsonSerializer.Deserialize<PermitInformationSubmitted>(x.Payload)!.AggregateId==second.Id).Payload)!;
        await desk.ReviewAsync(second.Id,new ReviewPermitViewModel {ExpectedVersion=2,Status=PermitStatus.Rejected,Note="Cannot proceed"},"staff");
        await portal.ReceiveAsync(await Snapshot(second.Id,3));
        check(await desk.ReceiveAsync(racing)=="Rejected","Information racing a final decision receives explicit rejection");
        await portal.ReceiveAsync(await Snapshot(second.Id,4));
        check((await portal.OwnAsync("owner",second.Id)) is {Status:PermitStatus.Rejected,PendingSubmissionId:null}
            && (await cdb.PermitSubmissions.SingleAsync(x=>x.Id==racing.MessageId)).Outcome==SubmissionOutcome.Rejected,
            "Rejected reply outcome clears pending without reopening request");
        check(await mdb.PermitAttachments.CountAsync(x=>x.RequestId==second.Id)==1,"Files from rejected reply are not added to municipal request");
        var third=await Create();
        await using var racingDb=new MunicipalityDbContext(mo); await racingDb.PermitRequests.SingleAsync(x=>x.Id==third.Id);
        var racingDesk=new MunicipalPermitService(racingDb);
        await desk.ReviewAsync(third.Id,new ReviewPermitViewModel {ExpectedVersion=1,Status=PermitStatus.UnderReview,Note="Review started"},"staff");
        try {await racingDesk.ReviewAsync(third.Id,new ReviewPermitViewModel {ExpectedVersion=1,Status=PermitStatus.Rejected,Note="Racing review"},"staff");throw new Exception("Expected concurrent review rejection");}
        catch(DbUpdateConcurrencyException) {check(true,"Permit version token blocks concurrent staff overwrite");}
        var hubClients=System.Reflection.DispatchProxy.Create<Microsoft.AspNetCore.SignalR.IHubClients,AppointmentHubClientsProxy>();
        var capture=(AppointmentHubClientsProxy)(object)hubClients;
        await new Baladi.CitizenPortal.Notifications.UpdateNotifier(new AppointmentHubContext(hubClients),cdb).NotifyAsync(JsonSerializer.SerializeToUtf8Bytes(approved),default);
        check(capture.UserId=="owner" && capture.Client.ArgumentCount==0,"Permit live hint targets owner without broadcasting file or request data");
        var services=new ServiceCollection().AddSingleton(desk).BuildServiceProvider();
        using var consumer=new Baladi.MunicipalityDesk.Messaging.PermitConsumer(null!,null!,Options.Create(new Baladi.MunicipalityDesk.Messaging.RabbitMqOptions()),
            services.GetRequiredService<IServiceScopeFactory>(),NullLogger<Baladi.MunicipalityDesk.Messaging.PermitConsumer>.Instance);
        check(await consumer.DispatchMessageAsync(JsonSerializer.SerializeToUtf8Bytes(first.Message),PermitRoutes.Submitted,
            new BasicProperties {Type=nameof(PermitRequestSubmitted),CorrelationId=first.Id.ToString()},services)=="Duplicate","Permit dispatcher routes initial requests to correct handler");
        check(await consumer.DispatchMessageAsync(JsonSerializer.SerializeToUtf8Bytes(info),PermitRoutes.Information,
            new BasicProperties {Type=nameof(PermitInformationSubmitted),CorrelationId=first.Id.ToString()},services)=="Duplicate","Permit dispatcher routes information replies to correct handler");
        await Reject(()=>consumer.DispatchMessageAsync(JsonSerializer.SerializeToUtf8Bytes(info),PermitRoutes.Information,
            new BasicProperties {Type=nameof(PermitInformationSubmitted),CorrelationId=Guid.NewGuid().ToString()},services),"Permit envelope rejects mismatched correlation");
    }
}
public sealed class MisreportedPermitFile : IFormFile
{
    public string ContentType=>"application/pdf";
    public string ContentDisposition=>"";
    public IHeaderDictionary Headers=>new HeaderDictionary();
    public long Length=>1;
    public string Name=>"Files";
    public string FileName=>"fake.pdf";
    public Stream OpenReadStream()=>new MemoryStream(new byte[PermitRules.MaxFileBytes+1]);
    public void CopyTo(Stream target)=>throw new NotSupportedException();
    public Task CopyToAsync(Stream target,CancellationToken token=default)=>throw new NotSupportedException();
}
