using CityGuide.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CityGuide.Web.Pages.Admin;

/// <summary>Second login step: the 6-digit authenticator code, or a one-time recovery code.</summary>
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimits.Login)]
public class LoginCodeModel(SignInManager<IdentityUser> signIn) : PageModel
{
    public string? Error { get; private set; }
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }
    [BindProperty(SupportsGet = true)] public bool Recovery { get; set; }

    public async Task<IActionResult> OnGetAsync() =>
        await signIn.GetTwoFactorAuthenticationUserAsync() is null ? RedirectToPage("/Admin/Login") : Page();

    public async Task<IActionResult> OnPostAsync(string? code, bool remember)
    {
        // The password step sets a short-lived cookie; without it (expired, or skipped) start over.
        if (await signIn.GetTwoFactorAuthenticationUserAsync() is null)
            return RedirectToPage("/Admin/Login");

        var result = Recovery
            ? await signIn.TwoFactorRecoveryCodeSignInAsync((code ?? "").Replace(" ", "").Trim()) // recovery codes contain a dash
            : await signIn.TwoFactorAuthenticatorSignInAsync(TwoFactor.CleanCode(code), isPersistent: true, rememberClient: remember);

        if (result.Succeeded)
            return LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : "/admin");

        Error = result.IsLockedOut
            ? "الحساب اتقفل مؤقتاً بسبب محاولات كتير. جرب بعد شوية."
            : Recovery ? "كود الاسترجاع غلط أو اتستخدم قبل كده." : "الكود غلط. تأكد إن الوقت على تليفونك مضبوط وجرب كود جديد.";
        return Page();
    }
}
