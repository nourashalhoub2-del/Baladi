using Baladi.MunicipalityDesk.Models;
using Baladi.MunicipalityDesk.Security;
using Baladi.MunicipalityDesk.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Baladi.MunicipalityDesk.Controllers;

[Authorize(Roles = RoleNames.Admin)]
public sealed class AdminUsersController : Controller
{
    private readonly UserManager<StaffUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly ILogger<AdminUsersController> _logger;

    public AdminUsersController(
        UserManager<StaffUser> userManager,
        RoleManager<IdentityRole> roleManager,
        ILogger<AdminUsersController> logger)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var users = _userManager.Users.OrderBy(user => user.FullName).ToList();
        var items = new List<StaffUserListItemViewModel>(users.Count);

        foreach (var user in users)
        {
            var roles = await _userManager.GetRolesAsync(user);
            items.Add(new StaffUserListItemViewModel
            {
                Id = user.Id,
                FullName = user.FullName,
                Email = user.Email ?? string.Empty,
                Roles = roles.ToList(),
                EmailConfirmed = user.EmailConfirmed,
                LockoutEnabled = user.LockoutEnabled
            });
        }

        return View(items);
    }

    [HttpGet]
    public IActionResult Create()
    {
        ViewData["Roles"] = RoleNames.All;
        return View(new CreateStaffUserViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateStaffUserViewModel model, CancellationToken cancellationToken)
    {
        ViewData["Roles"] = RoleNames.All;
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        if (!RoleNames.All.Contains(model.Role, StringComparer.Ordinal))
        {
            ModelState.AddModelError(nameof(model.Role), "Select a valid role.");
            return View(model);
        }

        var email = model.Email.Trim();
        if (await _userManager.FindByEmailAsync(email) is not null)
        {
            ModelState.AddModelError(nameof(model.Email), "A staff account with this email already exists.");
            return View(model);
        }

        var user = new StaffUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = model.FullName.Trim(),
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        var createResult = await _userManager.CreateAsync(user, model.Password);
        if (!createResult.Succeeded)
        {
            foreach (var error in createResult.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }

            return View(model);
        }

        await _userManager.AddToRoleAsync(user, model.Role);
        _logger.LogInformation("Admin created staff account {UserId} with role {Role}.", user.Id, model.Role);
        TempData["SuccessMessage"] = $"Staff account {email} was created.";
        return RedirectToAction(nameof(Index));
    }
}