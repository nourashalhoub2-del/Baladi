using Baladi.SharedContracts.Permits;
namespace Baladi.MunicipalityDesk.Models;
public sealed class PermitRequest
{
    public Guid Id { get; set; }
    public string Reference { get; set; } = "";
    public PermitKind Kind { get; set; }
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Details { get; set; } = "";
    public PermitStatus Status { get; set; }
    public string? StaffNote { get; set; }
    public long Version { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? UpdatedAtUtc { get; set; }
}
