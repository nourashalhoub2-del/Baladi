using Microsoft.AspNetCore.Identity;

namespace Baladi.MunicipalityDesk.Models;

/// <summary>
/// Municipal staff account stored only in BaladiMunicipalityDB.
/// </summary>
public sealed class StaffUser : IdentityUser
{
    public required string FullName { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
}