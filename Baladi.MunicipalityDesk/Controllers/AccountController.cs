using Baladi.MunicipalityDesk.ViewModels;
using Baladi.SharedContracts.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Baladi.MunicipalityDesk.Models;

namespace Baladi.MunicipalityDesk.Controllers;

[AllowAnonymous]
public sealed class AccountController : Controller
{
    private readonly SignInManager<StaffUser> _signInManager;
    private readonly IStringLocalizer<SharedResource> _text;
    private readonly ILogger<AccountController> _logger;

    public AccountController(
        SignInManager<StaffUser> signInManager,
        IStringLocalizer<SharedResource> text,
        ILogger<AccountController> logger)
    {
        _signInManager = signInManager;
        _text = text;
        _logger = logger;
    }

    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        return View(new StaffLoginViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(StaffLoginViewModel model, string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await _signInManager.PasswordSignInAsync(
            model.Email.Trim(),
            model.Password,
            model.RememberMe,
            lockoutOnFailure: true);

        if (result.Succeeded)
        {
            _logger.LogInformation("Staff user {Email} signed in.", model.Email);
            return RedirectToLocal(returnUrl);
        }

        if (result.IsLockedOut)
        {
            ModelState.AddModelError(string.Empty, _text["This account is temporarily locked. Try again later."]);
        }
        else
        {
            ModelState.AddModelError(string.Empty, _text["Invalid email or password."]);
        }

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    public IActionResult AccessDenied()
    {
        return View();
    }

    private IActionResult RedirectToLocal(string? returnUrl)
    {
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction(nameof(CasesController.Index), "Cases");
    }
}