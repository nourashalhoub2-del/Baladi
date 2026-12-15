using Baladi.MunicipalityDesk.Configuration;
using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Baladi.MunicipalityDesk.Data;

public sealed class StaffIdentitySeeder
{
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly UserManager<StaffUser> _userManager;
    private readonly SeedAdminOptions _seedOptions;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<StaffIdentitySeeder> _logger;

    public StaffIdentitySeeder(
        RoleManager<IdentityRole> roleManager,
        UserManager<StaffUser> userManager,
        IOptions<SeedAdminOptions> seedOptions,
        IHostEnvironment environment,
        ILogger<StaffIdentitySeeder> logger)
    {
        _roleManager = roleManager;
        _userManager = userManager;
        _seedOptions = seedOptions.Value;
        _environment = environment;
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

        foreach (var validator in _userManager.PasswordValidators)
        {
            var passwordCheck = await validator.ValidateAsync(_userManager, null!, _seedOptions.Password);
            if (!passwordCheck.Succeeded)
            {
                _logger.LogWarning(
                    "SeedAdmin:Password does not meet Identity password rules ({Errors}). " +
                    "Staff login will fail until you set a stronger password in User Secrets " +
                    "(minimum 8 characters, upper, lower, and a digit).",
                    string.Join("; ", passwordCheck.Errors.Select(error => error.Description)));
                return;
            }
        }

        var normalizedEmail = _seedOptions.Email.Trim();
        var existing = await _userManager.FindByEmailAsync(normalizedEmail);
        if (existing is not null)
        {
            await EnsureAdminRoleAsync(existing, cancellationToken);
            if (_environment.IsDevelopment())
            {
                await SyncDevelopmentPasswordAsync(existing, cancellationToken);
            }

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

    private async Task EnsureAdminRoleAsync(StaffUser user, CancellationToken cancellationToken)
    {
        if (!await _userManager.IsInRoleAsync(user, RoleNames.Admin))
        {
            var result = await _userManager.AddToRoleAsync(user, RoleNames.Admin);
            if (result.Succeeded)
            {
                _logger.LogInformation("Assigned Admin role to existing staff account {Email}.", user.Email);
            }
            else
            {
                _logger.LogWarning("Could not assign Admin role to {Email}: {Errors}",
                    user.Email, string.Join("; ", result.Errors.Select(error => error.Description)));
            }
        }
    }

    private async Task SyncDevelopmentPasswordAsync(StaffUser user, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        var result = await _userManager.ResetPasswordAsync(user, token, _seedOptions.Password!);
        if (result.Succeeded)
        {
            user.EmailConfirmed = true;
            user.LockoutEnd = null;
            user.AccessFailedCount = 0;
            await _userManager.UpdateAsync(user);
            _logger.LogInformation(
                "Development SeedAdmin password was synchronized for {Email}. Use the SeedAdmin:Password value from User Secrets.",
                user.Email);
        }
        else
        {
            _logger.LogWarning("Development password sync for {Email} failed: {Errors}",
                user.Email, string.Join("; ", result.Errors.Select(error => error.Description)));
        }
    }
}