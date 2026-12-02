using HrPortal.Data;
using HrPortal.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;

namespace HrPortal.Areas.Identity.Pages.Account.Manage;

/// <summary>
/// Passkeys: signing in with the fingerprint, face or screen lock of a
/// phone or computer instead of a password. Each one belongs to one
/// device and one portal, and can be taken off here at any time.
/// </summary>
public class PasskeysModel : PageModel
{
    public const int MaxPasskeys = 10;

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly AuditService _audit;
    private readonly ILogger<PasskeysModel> _logger;

    public PasskeysModel(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        AuditService audit,
        ILogger<PasskeysModel> logger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _audit = audit;
        _logger = logger;
    }

    public IList<UserPasskeyInfo> Passkeys { get; private set; } = new List<UserPasskeyInfo>();

    [TempData]
    public string? StatusMessage { get; set; }

    public static string IdOf(UserPasskeyInfo passkey) => WebEncoders.Base64UrlEncode(passkey.CredentialId);

    public async Task<IActionResult> OnGetAsync()
    {
        var user = await _userManager.GetUserAsync(User);

        if (user == null)
            return NotFound();

        Passkeys = (await _userManager.GetPasskeysAsync(user))
            .OrderByDescending(p => p.CreatedAt)
            .ToList();

        return Page();
    }

    public async Task<IActionResult> OnPostOptionsAsync()
    {
        var user = await _userManager.GetUserAsync(User);

        if (user == null)
            return NotFound();

        var entity = new PasskeyUserEntity
        {
            Id = await _userManager.GetUserIdAsync(user),
            Name = user.Email ?? user.UserName ?? string.Empty,
            DisplayName = string.IsNullOrWhiteSpace(user.FullName) ? user.Email ?? string.Empty : user.FullName
        };

        return Content(await _signInManager.MakePasskeyCreationOptionsAsync(entity), "application/json");
    }

    public async Task<IActionResult> OnPostAddAsync(string? credential, string? name)
    {
        var user = await _userManager.GetUserAsync(User);

        if (user == null)
            return NotFound();

        if (string.IsNullOrWhiteSpace(credential) || credential.Length > 16_000)
        {
            StatusMessage = "Error: the passkey could not be read. Try again.";
            return RedirectToPage();
        }

        if ((await _userManager.GetPasskeysAsync(user)).Count >= MaxPasskeys)
        {
            StatusMessage = $"Error: you already have {MaxPasskeys} passkeys. Remove one you no longer use first.";
            return RedirectToPage();
        }

        var result = await _signInManager.PerformPasskeyAttestationAsync(credential);

        if (!result.Succeeded || result.UserEntity.Id != await _userManager.GetUserIdAsync(user))
        {
            _logger.LogWarning("A passkey could not be set up: {Reason}", result.Failure?.Message ?? "it was made for somebody else");

            StatusMessage = "Error: the passkey could not be set up. Try again.";
            return RedirectToPage();
        }

        var passkey = result.Passkey;
        passkey.Name = Label(name);

        var saved = await _userManager.AddOrUpdatePasskeyAsync(user, passkey);

        if (!saved.Succeeded)
        {
            StatusMessage = "Error: the passkey could not be saved. Try again.";
            return RedirectToPage();
        }

        await _audit.LogAsync(
            AuditService.PasskeyAdded,
            nameof(ApplicationUser),
            user.Id.ToString(),
            $"Passkey \"{passkey.Name}\" set up for {Brand.Current.PortalName}.");

        StatusMessage = $"Done. Next time, choose \"Sign in with fingerprint or face\" on {passkey.Name}.";

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRemoveAsync(string? id)
    {
        var user = await _userManager.GetUserAsync(User);

        if (user == null)
            return NotFound();

        byte[] credentialId;

        try
        {
            credentialId = WebEncoders.Base64UrlDecode(id ?? string.Empty);
        }
        catch (FormatException)
        {
            return RedirectToPage();
        }

        var passkey = await _userManager.GetPasskeyAsync(user, credentialId);

        if (passkey == null)
            return RedirectToPage();

        await _userManager.RemovePasskeyAsync(user, credentialId);

        await _audit.LogAsync(
            AuditService.PasskeyRemoved,
            nameof(ApplicationUser),
            user.Id.ToString(),
            $"Passkey \"{passkey.Name}\" removed.");

        StatusMessage = $"\"{passkey.Name}\" can no longer be used to sign in.";

        return RedirectToPage();
    }

    private static string Label(string? name)
    {
        var clean = new string((name ?? string.Empty).Where(c => !char.IsControl(c)).ToArray()).Trim();

        if (clean.Length == 0)
            clean = "This device";

        return clean.Length > 60 ? clean[..60] : clean;
    }
}
