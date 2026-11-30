using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json;
using Baladi.CitizenPortal.Controllers;
using Baladi.CitizenPortal.Data;
using Baladi.CitizenPortal.Repositories;
using Baladi.CitizenPortal.Services;
using Baladi.CitizenPortal.ViewModels;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Messaging;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Repositories;
using Baladi.MunicipalityDesk.Services;
using Baladi.MunicipalityDesk.ViewModels;
using Baladi.SharedContracts;
using Baladi.SharedContracts.Enums;
using Baladi.SharedContracts.Messages;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

static class CaseManagementChecks
{
    public static async Task Run(Action<bool, string> check)
    {
        async Task Reject(Func<Task> action, string name)
        {
            try { await action(); throw new Exception("Expected validation: " + name); }
            catch (ValidationException) { check(true, name); }
        }
        var photo = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=");
        check(ReportPhoto.Validate(photo) == "image/png", "PNG is recognized from bytes");
        check(ReportPhoto.Validate(null) is null, "Photo is optional");
        await Reject(() => Task.Run(() => ReportPhoto.Validate("<svg>bad</svg>"u8.ToArray())), "Disguised SVG/non-image rejected");
        await Reject(() => Task.Run(() => ReportPhoto.Validate(new byte[ReportPhoto.MaxBytes + 1])), "Oversized photo rejected");
        await Reject(() => Task.Run(() => ReportPhoto.Validate(new byte[] {255,216,255,217})), "JPEG signature without a frame rejected");
        var huge = photo.ToArray(); huge[16] = 127;
        await Reject(() => Task.Run(() => ReportPhoto.Validate(huge)), "Oversized image dimensions rejected");

        await using var citizenDb = new CitizenDbContext(new DbContextOptionsBuilder<CitizenDbContext>()
            .UseInMemoryDatabase("photo-" + Guid.NewGuid()).Options);
        var protection = new EphemeralDataProtectionProvider();
        var citizenService = new ReportService(new ReportRepository(citizenDb), citizenDb,
            Options.Create(new Baladi.CitizenPortal.Messaging.RabbitMqOptions { ReportCreatedRoutingKey = "report.created" }),
            NullLogger<ReportService>.Instance, protection);
        var model = new CreateReportViewModel
        {
            SubmissionToken = protection.CreateProtector("Baladi.ReportSubmission.v1").Protect(Guid.NewGuid().ToString()),
            Category = "Pothole", Description = "A road problem", Location = "Test street",
            Photo = new FormFile(new MemoryStream(photo), 0, photo.Length, "Photo", "untrusted.svg")
            { Headers = new HeaderDictionary(), ContentType = "text/plain" }
        };
        var creation = await citizenService.CreateAsync("owner", model);
        var eventRow = await citizenDb.OutboxMessages.SingleAsync();
        var created = JsonSerializer.Deserialize<ReportCreated>(eventRow.Payload)!;
        check(created.PhotoContent!.SequenceEqual(photo) && creation.Report.PhotoContentType == "image/png",
            "Photo and report saved with outbox; user filename/MIME ignored");
        check(eventRow.Payload.Length < 1024 * 1024, "Photo event fits consumer payload limit");
        check((await new ReportRepository(citizenDb).GetAllForCitizenAsync("owner")).Single().PhotoContent is null,
            "Citizen list avoids fetching photo blobs");
        var controller = new ReportsController(citizenService, NullLogger<ReportsController>.Instance, protection)
        { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        controller.HttpContext.User = Principal("other");
        check(await controller.Photo(created.ReportId, default) is NotFoundResult, "Another citizen cannot download report photo");
        controller.HttpContext.User = Principal("owner");
        check(await controller.Photo(created.ReportId, default) is FileContentResult image && image.ContentType == "image/png",
            "Owner can view photo through authenticated endpoint");

        var dbOptions = new DbContextOptionsBuilder<MunicipalityDbContext>()
            .UseInMemoryDatabase("management-" + Guid.NewGuid()).Options;
        await using var db = new MunicipalityDbContext(dbOptions);
        var history = new CaseHistoryService(new CaseHistoryRepository(db));
        var mq = Options.Create(new RabbitMqOptions { CaseStatusChangedRoutingKey = "case.status.changed" });
        var caseService = new CaseService(new CaseRepository(db), db, mq, history, new NoOpStaffRealtimeNotifier(), NullLogger<CaseService>.Instance);
        await caseService.CreateFromReportAsync(created);
        var item = await db.Cases.SingleAsync();
        check(item.PhotoContent!.SequenceEqual(photo) && item.SlaDueAtUtc == created.CreatedAtUtc.AddHours(72),
            "Municipality stores photo locally from RabbitMQ contract with initial SLA");
        item.Status = ReportStatus.UnderReview;
        await db.SaveChangesAsync();
        await Reject(() => caseService.UpdateStatusAsync(item.ReportId, ReportStatus.Assigned, 0),
            "Cannot mark a case Assigned before assigning responsibility");
        var department = new Department { Name = "Roads", DefaultSlaHours = 72 };
        var other = new Department { Name = "Sanitation" };
        var inactive = new Department { Name = "Inactive", IsActive = false };
        var crew = new Crew { Name = "Road crew", DepartmentId = department.Id };
        var wrongCrew = new Crew { Name = "Other crew", DepartmentId = other.Id };
        var employee = new StaffUser { Id = "employee", FullName = "Assigned employee", UserName = "employee" };
        var noRole = new StaffUser { Id = "no-role", FullName = "No role", UserName = "no-role" };
        var role = new IdentityRole("Staff") { Id = "staff-role" };
        db.AddRange(department, other, inactive, crew, wrongCrew, employee, noRole, role);
        db.UserRoles.Add(new IdentityUserRole<string> { UserId = employee.Id, RoleId = role.Id });
        await db.SaveChangesAsync();
        var management = new CaseManagementService(db, history, mq);
        var form = await management.LoadAsync(item.ReportId);
        check(form.Departments.Count == 2 && form.Employees.Count == 1, "Assignment options exclude inactive departments and roleless users");
        form.DepartmentId = department.Id; form.CrewId = wrongCrew.Id;
        await Reject(() => management.UpdateAsync(item.ReportId, form, "actor", "Manager"), "Cross-department crew assignment rejected");
        form.CrewId = crew.Id; form.DepartmentId = inactive.Id;
        await Reject(() => management.UpdateAsync(item.ReportId, form, "actor", "Manager"), "Inactive department rejected");
        form.DepartmentId = department.Id; form.AssignedStaffId = noRole.Id;
        await Reject(() => management.UpdateAsync(item.ReportId, form, "actor", "Manager"), "Roleless employee assignment rejected");
        form.AssignedStaffId = employee.Id; form.Priority = CasePriority.Urgent;
        form.ScheduledForUtc = DateTime.UtcNow.AddHours(-1);
        await Reject(() => management.UpdateAsync(item.ReportId, form, "actor", "Manager"), "New visit in the past rejected");
        form.ScheduledForUtc = DateTime.UtcNow.AddHours(1); form.SlaDueAtUtc = null;
        await management.UpdateAsync(item.ReportId, form, "actor", "Manager");
        var saved = await db.Cases.AsNoTracking().SingleAsync();
        var snapshot = JsonSerializer.Deserialize<CaseStatusChanged>((await db.OutboxMessages.SingleAsync()).Payload)!;
        check(saved.Version == 1 && saved.DepartmentId == department.Id && saved.CrewId == crew.Id
            && saved.AssignedStaffId == employee.Id && saved.Priority == CasePriority.Urgent,
            "Assignment, priority and municipal revision persist");
        check(saved.SlaDueAtUtc == saved.CreatedAtUtc.AddHours(4), "Urgent SLA calculated from report creation");
        check(snapshot.HasManagementSnapshot && snapshot.DepartmentName == "Roads" && snapshot.CrewName == "Road crew"
            && snapshot.ScheduledForUtc == saved.ScheduledForUtc && snapshot.SlaDueAtUtc == saved.SlaDueAtUtc,
            "Management snapshot queued for citizen synchronization");
        check(await db.CaseHistory.AnyAsync(x => x.EventType == "CaseManagementUpdated" && x.ActorUserId == "actor"),
            "Management change audited with staff identity");
        try { await management.UpdateAsync(item.ReportId, form, "actor", "Manager"); throw new Exception("Expected stale form rejection"); }
        catch (DbUpdateConcurrencyException) { check(true, "Stale management form rejected"); }

        await using var concurrent = new MunicipalityDbContext(dbOptions);
        var concurrentService = new CaseManagementService(concurrent,
            new CaseHistoryService(new CaseHistoryRepository(concurrent)), mq);
        var concurrentForm = await concurrentService.LoadAsync(item.ReportId);
        // Track the original revision to simulate an in-flight request racing another save.
        await concurrent.Cases.SingleAsync();
        var first = await management.LoadAsync(item.ReportId);
        first.Priority = CasePriority.High;
        await management.UpdateAsync(item.ReportId, first, "actor", "Manager");
        try { await concurrentService.UpdateAsync(item.ReportId, concurrentForm, "actor", "Manager"); throw new Exception("Expected concurrent write rejection"); }
        catch (DbUpdateConcurrencyException) { check(true, "EF concurrency token blocks a racing management write"); }

        var catalog = new OperationsCatalogService(db);
        await Reject(() => catalog.DeleteDepartmentAsync(department.Id, default), "Referenced department cannot be deleted");
        await Reject(() => catalog.DeleteCrewAsync(crew.Id, default), "Referenced crew cannot be deleted");
        await Reject(() => catalog.SaveCrewAsync(new Crew { Id = crew.Id, Name = crew.Name,
            DepartmentId = other.Id }, default), "Referenced crew cannot move to another department");
        await Reject(() => catalog.SaveDepartmentAsync(new Department { Name = department.Name }, default),
            "Duplicate department rejected");
        var unused = new Department { Name = "Unused" };
        await catalog.SaveDepartmentAsync(unused, default);
        await catalog.DeleteDepartmentAsync(unused.Id, default);
        check(!await db.Departments.AnyAsync(x => x.Id == unused.Id), "Unused department supports create and delete");
        item.Status = ReportStatus.Resolved; item.ResolvedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        var completed = await management.LoadAsync(item.ReportId);
        await Reject(() => management.UpdateAsync(item.ReportId, completed, "actor", "Manager"), "Completed case cannot be reassigned");
        var now = DateTimeOffset.UtcNow;
        check(CaseRules.SlaState(ReportStatus.InProgress, now.AddHours(-1), null, now) == "Overdue", "Open case overdue detected");
        check(CaseRules.SlaState(ReportStatus.Resolved, now.AddHours(1), now, now) == "Met", "On-time resolution meets SLA");
        check(CaseRules.SlaState(ReportStatus.Closed, now.AddHours(-1), now, now) == "Resolved late", "Late resolution remains late after closure");
        check(CaseRules.SlaState(ReportStatus.Cancelled, now.AddHours(-1), null, now) == "Not applicable", "Cancelled case excluded from overdue SLA");
    }
    private static ClaimsPrincipal Principal(string id) => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id)], "test"));
}
