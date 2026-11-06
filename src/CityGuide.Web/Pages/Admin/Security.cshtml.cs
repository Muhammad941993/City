using CityGuide.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace CityGuide.Web.Pages.Admin;

/// <summary>Turn 2-step login (authenticator app + recovery codes) on or off for the admin account.</summary>
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimits.Login)]
public class SecurityModel(UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn, IOptions<IdentityOptions> options) : PageModel
{
    public bool Enabled { get; private set; }
    public string? SharedKey { get; private set; }
    public string? QrUri { get; private set; }
    public int RecoveryLeft { get; private set; }

    /// <summary>Shown once, right after 2-step login is turned on.</summary>
    public List<string> RecoveryCodes { get; private set; } = new();

    [TempData] public string? Flash { get; set; }
    public string? Error { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        await LoadAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnPostEnableAsync(string? code)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();

        if (!user.TwoFactorEnabled && await VerifyAsync(user, code))
        {
            await users.SetTwoFactorEnabledAsync(user, true);
            RecoveryCodes = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, TwoFactor.RecoveryCodeCount) ?? []).ToList();
            await signIn.RefreshSignInAsync(user);
        }
        else if (!user.TwoFactorEnabled)
        {
            Error = "الكود غلط. جرب كود جديد من التطبيق.";
        }

        await LoadAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnPostDisableAsync(string? password, string? code)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();

        if (!user.TwoFactorEnabled)
            return RedirectToPage();

        if (string.IsNullOrEmpty(password) || !await users.CheckPasswordAsync(user, password) || !await VerifyAsync(user, code))
        {
            Error = "كلمة السر أو الكود غلط.";
            await LoadAsync(user);
            return Page();
        }

        await users.SetTwoFactorEnabledAsync(user, false);
        await users.ResetAuthenticatorKeyAsync(user); // the old phone's key stops working
        await users.RemoveAuthenticationTokenAsync(user, "[AspNetUserStore]", "RecoveryCodes");
        Flash = "تم إيقاف التحقق بخطوتين.";
        return RedirectToPage();
    }

    private Task<bool> VerifyAsync(IdentityUser user, string? code) =>
        users.VerifyTwoFactorTokenAsync(user, options.Value.Tokens.AuthenticatorTokenProvider, TwoFactor.CleanCode(code));

    private async Task LoadAsync(IdentityUser user)
    {
        Enabled = user.TwoFactorEnabled;
        if (Enabled)
        {
            RecoveryLeft = await users.CountRecoveryCodesAsync(user);
            return;
        }

        var key = await users.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            await users.ResetAuthenticatorKeyAsync(user);
            key = await users.GetAuthenticatorKeyAsync(user);
        }
        SharedKey = TwoFactor.FormatKey(key!);
        QrUri = TwoFactor.QrDataUri(TwoFactor.OtpUri(user.Email ?? user.UserName ?? "admin", key!));
    }
}
