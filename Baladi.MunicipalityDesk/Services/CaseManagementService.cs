using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Baladi.MunicipalityDesk.Data;
using Baladi.MunicipalityDesk.Messaging;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Security;
using Baladi.MunicipalityDesk.ViewModels;
using Baladi.SharedContracts.Messages;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
namespace Baladi.MunicipalityDesk.Services;

public sealed class CaseManagementService(MunicipalityDbContext db, ICaseHistoryService history,
    IOptions<RabbitMqOptions> options) : ICaseManagementService
{
    public async Task<ManageCaseViewModel> LoadAsync(Guid id, CancellationToken token = default)
    {
        var item = await db.Cases.AsNoTracking().SingleOrDefaultAsync(x => x.ReportId == id, token)
            ?? throw new KeyNotFoundException();
        var model = new ManageCaseViewModel
        {
            ReportId = id, CaseNumber = item.CaseNumber, ExpectedVersion = item.Version,
            Priority = item.Priority, DepartmentId = item.DepartmentId, AssignedStaffId = item.AssignedStaffId,
            CrewId = item.CrewId, ScheduledForUtc = item.ScheduledForUtc?.UtcDateTime,
            SlaDueAtUtc = item.SlaDueAtUtc?.UtcDateTime
        };
        await FillOptionsAsync(model, token);
        return model;
    }
    public async Task FillOptionsAsync(ManageCaseViewModel model, CancellationToken token = default)
    {
        if (model.ReportId != Guid.Empty && string.IsNullOrWhiteSpace(model.CaseNumber))
            model.CaseNumber = await db.Cases.AsNoTracking().Where(x => x.ReportId == model.ReportId)
                .Select(x => x.CaseNumber).SingleOrDefaultAsync(token) ?? throw new KeyNotFoundException();
        model.Departments = await db.Departments.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name)
            .Select(x => new SelectListItem(x.Name, x.Id.ToString())).ToListAsync(token);
        model.Crews = await (from crew in db.Crews.AsNoTracking()
            join department in db.Departments on crew.DepartmentId equals department.Id
            where crew.IsActive && department.IsActive
            orderby department.Name, crew.Name
            select new SelectListItem(department.Name + " / " + crew.Name, crew.Id.ToString())).ToListAsync(token);
        var now = DateTimeOffset.UtcNow;
        model.Employees = await db.Users.AsNoTracking()
            .Where(x => (x.LockoutEnd == null || x.LockoutEnd <= now)
                && db.UserRoles.Any(ur => ur.UserId == x.Id && db.Roles.Any(r => r.Id == ur.RoleId
                    && (r.Name == RoleNames.Admin || r.Name == RoleNames.Manager || r.Name == RoleNames.Staff))))
            .OrderBy(x => x.FullName).Select(x => new SelectListItem(x.FullName, x.Id)).ToListAsync(token);
    }
    public async Task UpdateAsync(Guid id, ManageCaseViewModel model, string actorId, string actorName,
        CancellationToken token = default)
    {
        Validator.ValidateObject(model, new ValidationContext(model), true);
        var item = await db.Cases.SingleOrDefaultAsync(x => x.ReportId == id, token) ?? throw new KeyNotFoundException();
        if (CaseRules.IsTerminal(item.Status)) throw new ValidationException("Completed, rejected and cancelled cases cannot be reassigned.");
        if (item.Version != model.ExpectedVersion || item.Version == long.MaxValue)
            throw new DbUpdateConcurrencyException("This case changed. Reload and review it before saving.");
        Department? department = null;
        Crew? crew = null;
        StaffUser? employee = null;
        if (model.DepartmentId is { } departmentId)
            department = await db.Departments.SingleOrDefaultAsync(x => x.Id == departmentId && x.IsActive, token)
                ?? throw new ValidationException("Choose an active department.");
        if (model.CrewId is { } crewId)
        {
            crew = await db.Crews.SingleOrDefaultAsync(x => x.Id == crewId && x.IsActive, token)
                ?? throw new ValidationException("Choose an active crew.");
            if (department is null || crew.DepartmentId != department.Id)
                throw new ValidationException("The crew must belong to the selected department.");
        }
        if (!string.IsNullOrWhiteSpace(model.AssignedStaffId))
        {
            employee = await db.Users.SingleOrDefaultAsync(x => x.Id == model.AssignedStaffId, token)
                ?? throw new ValidationException("Employee does not exist.");
            var now = DateTimeOffset.UtcNow;
            if (department is null || employee.LockoutEnd > now
                || !await db.UserRoles.AnyAsync(ur => ur.UserId == employee.Id && db.Roles.Any(r => r.Id == ur.RoleId
                    && (r.Name == RoleNames.Admin || r.Name == RoleNames.Manager || r.Name == RoleNames.Staff)), token))
                throw new ValidationException("Choose an available municipal employee and a department.");
        }
        if (item.Status is Baladi.SharedContracts.Enums.ReportStatus.Assigned or Baladi.SharedContracts.Enums.ReportStatus.InProgress
            && (department is null || (crew is null && employee is null)))
            throw new ValidationException("Assigned and in-progress cases must retain a department and an employee or crew.");
        var scheduled = Utc(model.ScheduledForUtc);
        if (scheduled.HasValue && (department is null || (crew is null && employee is null)))
            throw new ValidationException("Assign an employee or crew before scheduling a visit.");
        if (scheduled.HasValue && scheduled != item.ScheduledForUtc && scheduled < DateTimeOffset.UtcNow)
            throw new ValidationException("A new visit must be scheduled in the future (UTC).");
        var due = Utc(model.SlaDueAtUtc) ?? item.CreatedAtUtc.AddHours(CaseRules.SlaHours(model.Priority, department?.DefaultSlaHours ?? 72));
        if (due < item.CreatedAtUtc) throw new ValidationException("Deadline cannot precede the report creation time.");
        var old = $"{item.Priority}; {item.DepartmentName}; {item.AssignedStaffName}; {item.CrewName}; visit {item.ScheduledForUtc:u}; due {item.SlaDueAtUtc:u}";
        item.Department = department?.Name ?? Baladi.SharedContracts.DepartmentCatalog.ResolveDepartment(item.Category);
        item.Priority = model.Priority; item.DepartmentId = department?.Id; item.DepartmentName = department?.Name;
        item.CrewId = crew?.Id; item.CrewName = crew?.Name;
        item.AssignedStaffId = employee?.Id; item.AssignedStaffName = employee?.FullName;
        item.ScheduledForUtc = scheduled; item.SlaDueAtUtc = due;
        item.Version++;
        var updated = DateTimeOffset.UtcNow;
        item.UpdatedAtUtc = item.UpdatedAtUtc.HasValue && item.UpdatedAtUtc > updated ? item.UpdatedAtUtc : updated;
        var snapshot = CaseSnapshot.Create(item, Guid.NewGuid());
        db.OutboxMessages.Add(new OutboxMessage
        {
            MessageId = snapshot.MessageId, MessageType = nameof(CaseStatusChanged), RoutingKey = options.Value.CaseStatusChangedRoutingKey,
            Payload = JsonSerializer.Serialize(snapshot), CreatedAtUtc = snapshot.UpdatedAtUtc
        });
        var next = $"{item.Priority}; {item.DepartmentName}; {item.AssignedStaffName}; {item.CrewName}; visit {scheduled:u}; due {due:u}";
        await history.RecordAsync(id, "CaseManagementUpdated", old, next, actorId, actorName,
            "Assignment, priority, schedule or SLA updated", snapshot.UpdatedAtUtc, token);
        // One SaveChanges transaction includes the conditional version update, history and outbox.
        await db.SaveChangesAsync(token);
    }
    private static DateTimeOffset? Utc(DateTime? value) => value is null ? null
        : new DateTimeOffset(DateTime.SpecifyKind(value.Value, DateTimeKind.Utc));
}
