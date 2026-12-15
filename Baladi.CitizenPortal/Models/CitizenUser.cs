using Microsoft.AspNetCore.Identity;

namespace Baladi.CitizenPortal.Models;

/// <summary>
/// Citizen account stored only in BaladiCitizenDB.
/// </summary>
public sealed class CitizenUser : IdentityUser
{
    public required string FullName { get; set; }

    public DateTimeOffset RegisteredAtUtc { get; set; }
}