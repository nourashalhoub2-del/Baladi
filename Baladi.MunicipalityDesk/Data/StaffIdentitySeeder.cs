using Baladi.MunicipalityDesk.Configuration;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Baladi.MunicipalityDesk.Data;

public sealed class StaffIdentitySeeder
{
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly UserManager<StaffUser> _userManager;
    private readonly SeedAdminOptions _seedOptions;
    private readonly ILogger<StaffIdentitySeeder> _logger;

    public StaffIdentitySeeder(
        RoleManager<IdentityRole> roleManager,
        UserManager<StaffUser> userManager,
        IOptions<SeedAdminOptions> seedOptions,
        ILogger<StaffIdentitySeeder> logger)
    {
        _roleManager = roleManager;
        _userManager = userManager;
        _seedOptions = seedOptions.Value;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        foreach (var role in RoleNames.All)
        {
            if (!await _roleManager.RoleExistsAsync(role))
            {
                var result = await _roleManager.CreateAsync(new IdentityRole(role));
                if (!result.Succeeded)
                {
                    _logger.LogWarning("Could not create role {Role}: {Errors}",
                        role, string.Join("; ", result.Errors.Select(error => error.Description)));
                }
            }
        }

        if (string.IsNullOrWhiteSpace(_seedOptions.Email) || string.IsNullOrWhiteSpace(_seedOptions.Password))
        {
            _logger.LogInformation(
                "SeedAdmin credentials are not configured; skipping default admin creation. " +
                "Set SeedAdmin:Email and SeedAdmin:Password in User Secrets for local bootstrap.");
            return;
        }

        var normalizedEmail = _seedOptions.Email.Trim();
        var existing = await _userManager.FindByEmailAsync(normalizedEmail);
        if (existing is not null)
        {
            return;
        }

        var admin = new StaffUser
        {
            UserName = normalizedEmail,
            Email = normalizedEmail,
            EmailConfirmed = true,
            FullName = _seedOptions.FullName.Trim(),
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        var createResult = await _userManager.CreateAsync(admin, _seedOptions.Password);
        if (!createResult.Succeeded)
        {
            _logger.LogWarning("Default admin account was not created: {Errors}",
                string.Join("; ", createResult.Errors.Select(error => error.Description)));
            return;
        }

        await _userManager.AddToRoleAsync(admin, RoleNames.Admin);
        _logger.LogInformation("Default admin account {Email} was created.", normalizedEmail);
    }
}