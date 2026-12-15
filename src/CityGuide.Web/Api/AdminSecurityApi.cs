using CityGuide.Web.Services;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace CityGuide.Web.Api;

// ---------- shapes ----------

/// <summary>2-step login state. While it is off, <see cref="SharedKey"/> and <see cref="QrUri"/> let the admin pair an authenticator app.</summary>
public record AdminSecurity(bool Enabled, int RecoveryLeft, int RecoveryTotal, string? SharedKey, string? QrUri);

public record EnableTwoFactorBody(string? Code);

public record DisableTwoFactorBody(string? Password, string? Code);

/// <summary>The recovery codes are returned once, right after turning 2-step login on; they are never readable again.</summary>
public record EnableTwoFactorResult(List<string> RecoveryCodes);

/// <summary>Turn 2-step login on or off for the signed-in admin (decision 038). Same checks as the Razor page; rate limited like the login.</summary>
public static class AdminSecurityApi
{
    public static void MapAdminSecurity(this RouteGroupBuilder secure)
    {
        var g = secure.MapGroup("/security").RequireRateLimiting(RateLimits.Login);
        g.MapGet("", State);
        g.MapPost("/enable", Enable);
        g.MapPost("/disable", Disable);
    }

    private static Task<bool> Verify(UserManager<IdentityUser> users, IOptions<IdentityOptions> options, IdentityUser user, string? code) =>
        users.VerifyTwoFactorTokenAsync(user, options.Value.Tokens.AuthenticatorTokenProvider, TwoFactor.CleanCode(code));

    private static async Task<Results<Ok<AdminSecurity>, UnauthorizedHttpResult>> State(HttpContext ctx, UserManager<IdentityUser> users)
    {
        var user = await users.GetUserAsync(ctx.User);
        if (user is null) return TypedResults.Unauthorized();
        if (user.TwoFactorEnabled)
            return TypedResults.Ok(new AdminSecurity(true, await users.CountRecoveryCodesAsync(user), TwoFactor.RecoveryCodeCount, null, null));

        var key = await users.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            await users.ResetAuthenticatorKeyAsync(user);
            key = await users.GetAuthenticatorKeyAsync(user);
        }
        return TypedResults.Ok(new AdminSecurity(false, 0, TwoFactor.RecoveryCodeCount, TwoFactor.FormatKey(key!),
            TwoFactor.QrDataUri(TwoFactor.OtpUri(user.Email ?? user.UserName ?? "admin", key!))));
    }

    private static async Task<Results<Ok<EnableTwoFactorResult>, BadRequest<ActionMessage>, UnauthorizedHttpResult>> Enable(
        EnableTwoFactorBody body, HttpContext ctx, UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn, IOptions<IdentityOptions> options)
    {
        var user = await users.GetUserAsync(ctx.User);
        if (user is null) return TypedResults.Unauthorized();
        if (user.TwoFactorEnabled)
            return TypedResults.BadRequest(new ActionMessage("التحقق بخطوتين شغّال بالفعل."));
        if (!await Verify(users, options, user, body.Code))
            return TypedResults.BadRequest(new ActionMessage("الكود غلط. جرب كود جديد من التطبيق."));

        await users.SetTwoFactorEnabledAsync(user, true);
        var codes = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, TwoFactor.RecoveryCodeCount) ?? []).ToList();
        await signIn.RefreshSignInAsync(user);
        return TypedResults.Ok(new EnableTwoFactorResult(codes));
    }

    private static async Task<Results<Ok<ActionMessage>, BadRequest<ActionMessage>, UnauthorizedHttpResult>> Disable(
        DisableTwoFactorBody body, HttpContext ctx, UserManager<IdentityUser> users, IOptions<IdentityOptions> options)
    {
        var user = await users.GetUserAsync(ctx.User);
        if (user is null) return TypedResults.Unauthorized();
        if (!user.TwoFactorEnabled)
            return TypedResults.Ok(new ActionMessage("التحقق بخطوتين مش شغّال."));

        if (string.IsNullOrEmpty(body.Password) || !await users.CheckPasswordAsync(user, body.Password) || !await Verify(users, options, user, body.Code))
            return TypedResults.BadRequest(new ActionMessage("كلمة السر أو الكود غلط."));

        await users.SetTwoFactorEnabledAsync(user, false);
        await users.ResetAuthenticatorKeyAsync(user); // the old phone's key stops working
        await users.RemoveAuthenticationTokenAsync(user, "[AspNetUserStore]", "RecoveryCodes");
        return TypedResults.Ok(new ActionMessage("تم إيقاف التحقق بخطوتين."));
    }
}
