using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CityGuide.Web.Pages.Admin;

[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(CityGuide.Web.Services.RateLimits.Login)]
public class LoginModel(SignInManager<IdentityUser> signIn) : PageModel
{
    public string? Email { get; private set; }
    public string? Error { get; private set; }
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }

    public IActionResult OnGet() => User.Identity?.IsAuthenticated == true ? Redirect("/admin") : Page();

    public async Task<IActionResult> OnPostAsync(string email, string password)
    {
        Email = email;
        var result = await signIn.PasswordSignInAsync(email, password, isPersistent: true, lockoutOnFailure: true);
        if (result.Succeeded)
            return LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : "/admin");
        if (result.RequiresTwoFactor)
            return RedirectToPage("/Admin/LoginCode", new { returnUrl = Url.IsLocalUrl(ReturnUrl) ? ReturnUrl : null });

        Error = result.IsLockedOut ? "الحساب اتقفل مؤقتاً بسبب محاولات كتير. جرب بعد شوية." : "الإيميل أو كلمة السر غلط.";
        return Page();
    }

    public async Task<IActionResult> OnPostLogoutAsync()
    {
        await signIn.SignOutAsync();
        return Redirect("/");
    }
}
