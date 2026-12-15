using Baladi.MunicipalityDesk.Models;
using Baladi.SharedContracts.Messages;
namespace Baladi.MunicipalityDesk.Services;
public static class CaseSnapshot
{
    public static CaseStatusChanged Create(MunicipalCase item, Guid messageId) => new()
    {
        MessageId = messageId, ReportId = item.ReportId, CaseNumber = item.CaseNumber,
        Status = item.Status, Version = item.Version, UpdatedAtUtc = item.UpdatedAtUtc!.Value,
        Category = item.Category, Description = item.Description, Location = item.Location,
        HasManagementSnapshot = true, Priority = item.Priority, DepartmentName = item.DepartmentName,
        AssignedStaffName = item.AssignedStaffName, CrewName = item.CrewName,
        ScheduledForUtc = item.ScheduledForUtc, SlaDueAtUtc = item.SlaDueAtUtc, ResolvedAtUtc = item.ResolvedAtUtc
    };
}
