namespace Baladi.MunicipalityDesk.Configuration;

public sealed class SeedAdminOptions
{
    public const string SectionName = "SeedAdmin";

    public string? Email { get; set; }

    public string? Password { get; set; }

    public string FullName { get; set; } = "Baladi Administrator";
}