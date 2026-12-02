

using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using HrPortal.Data;
using HrPortal.Security;
using HrPortal.Services;

namespace HrPortal.Areas.Identity.Pages.Account;

public class LoginModel : PageModel
{
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly ILogger<LoginModel> _logger;

    public LoginModel(SignInManager<ApplicationUser> signInManager, ILogger<LoginModel> logger)
    {
        _signInManager = signInManager;
        _logger = logger;
    }

    [BindProperty]
    public InputModel Input { get; set; } = default!;

    public IList<AuthenticationScheme>? ExternalLogins { get; set; }

    public string? ReturnUrl { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public class InputModel
    {
        [Required]
        [EmailAddress]
        public string Email { get; set; } = default!;

        [Required]
        [DataType(DataType.Password)]
        public string Password { get; set; } = default!;

        [Display(Name = "Remember me?")]
        public bool RememberMe { get; set; }
    }

    public async Task OnGetAsync(string? returnUrl = null)
    {
        if (!string.IsNullOrEmpty(ErrorMessage))
        {
            ModelState.AddModelError(string.Empty, ErrorMessage);
        }

        returnUrl ??= Url.Content("~/");

        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);

        ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();

        ReturnUrl = returnUrl;
    }

    /// <summary>What the phone needs to ask for a passkey. Nothing in it names anybody.</summary>
    public async Task<IActionResult> OnPostPasskeyOptionsAsync()
    {
        return Content(await _signInManager.MakePasskeyRequestOptionsAsync(null!), "application/json");
    }

    public async Task<IActionResult> OnPostPasskeyAsync(string? credential, string? returnUrl = null)
    {
        returnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Content("~/");
        ModelState.Clear();

        if (string.IsNullOrWhiteSpace(credential) || credential.Length > 16_000 ||
            _signInManager is not EmployeeSignInManager signIn)
        {
            ModelState.AddModelError(string.Empty, "That passkey could not be read. Sign in with your password instead.");
            return Page();
        }

        var result = await signIn.SignInWithPasskeyAsync(credential);

        if (result.Succeeded)
        {
            _logger.LogInformation("User logged in with a passkey.");
            return LocalRedirect(returnUrl);
        }

        if (result.IsLockedOut)
            return RedirectToPage("./Lockout");

        ModelState.AddModelError(
            string.Empty,
            signIn.RefusedHomeCompany is { } home && home.Key != Brand.Current.Key
                ? $"Your account is not set up for {Brand.Current.PortalName}. " +
                  $"Please sign in through {CompanyService.PortalOf(home)} instead."
                : "That passkey was not accepted here. Sign in with your password, then set one up again on My account.");

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
    {
        returnUrl ??= Url.Content("~/");

        ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();

        if (ModelState.IsValid)
        {
            var result = await _signInManager.PasswordSignInAsync(Input.Email, Input.Password, Input.RememberMe, lockoutOnFailure: true);
            if (result.Succeeded)
            {
                _logger.LogInformation("User logged in.");
                return LocalRedirect(returnUrl);
            }
            if (result.RequiresTwoFactor)
            {
                return RedirectToPage("./LoginWith2fa", new { ReturnUrl = returnUrl, RememberMe = Input.RememberMe });
            }
            if (result.IsLockedOut)
            {
                _logger.LogWarning("User account locked out.");
                return RedirectToPage("./Lockout");
            }
            if (result.IsNotAllowed &&
                _signInManager is EmployeeSignInManager { RefusedHomeCompany: { } home } &&
                home.Key != Brand.Current.Key)
            {
                ModelState.AddModelError(
                    string.Empty,
                    $"Your account is not set up for {Brand.Current.PortalName}. " +
                    $"Please sign in through {CompanyService.PortalOf(home)} instead.");
                return Page();
            }
            else
            {
                ModelState.AddModelError(string.Empty, "Invalid login attempt.");
                return Page();
            }
        }

        return Page();
    }
}
