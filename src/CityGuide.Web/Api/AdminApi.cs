using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CityGuide.Web.Api;

// ---------- shapes ----------

public record LoginBody(string? Email, string? Password);

/// <summary>Second login step: the authenticator code (or a recovery code when <see cref="Recovery"/>).</summary>
public record LoginCodeBody(string? Code, bool Remember, bool Recovery);

/// <summary><see cref="Status"/> is "ok" (signed in), "twoFactor" (password accepted, code needed), or "error".</summary>
public record LoginResult(string Status, string? Error);

public record AdminMe(string Email);

public record AdminStats(int Pending, int PublishedProperties, int PublishedPlaces, int NewSuggestions, int ClosedThisMonth);

public record AdminPendingProperty(
    int Id, string Title, string PriceText, string Area, int ImageCount, string? ThumbUrl, string Ago, string AdvertiserName,
    string PhoneDisplay, bool IsOwner, string AdvertiserText, string? Description, string? WhatsAppLink);

public record AdminPlaceSummary(string Name, string PhoneDisplay, string Category, string Area, string Hours);

public record AdminPendingPlace(
    int Id, string Name, bool IsCorrection, string Category, string Area, string Ago, string PhoneDisplay, string? WhatsAppDisplay,
    string Hours, string? Description, string? SubmitterName, string? SubmitterPhoneDisplay, string? SubmitterWhatsAppLink,
    AdminPlaceSummary? Original);

public record AdminExpiring(int Id, string Title, string PriceText, string ExpiresText, string? WhatsAppLink, string ClosedText, bool AutoDelete);

public record AdminReport(
    int Id, bool IsRemoval, int? PlaceId, string? PlaceName, string? PlacePhoneDisplay, int? PropertyId, string? PropertyTitle,
    string Ago, string Message);

public record NameCount(string Name, int Count);

public record AdminQueue(
    bool PropertiesEnabled, AdminStats Stats, List<AdminPendingProperty> PendingProperties, List<AdminPendingPlace> PendingPlaces,
    List<AdminExpiring> Expiring, List<AdminReport> Reports, List<NameCount> TopCategories, int DefaultDays);

/// <summary>Why a listing is refused or turned down (optional text for the advertiser's record).</summary>
public record ReasonBody(string? Reason);

/// <summary>Optional body of approve/renew: how many days the property stays published (the admin's default when missing).</summary>
public record DaysBody(int? Days);

/// <summary>
/// The admin area as JSON endpoints under <c>/api/v1/admin</c> (decision 036). Login is the same as the Razor pages (Identity,
/// password + authenticator code, lockout): the admin cookie is set by these endpoints, the Worker relays it to the browser and
/// sends it back on every admin call. Everything except the login endpoints needs the signed-in admin; others get 401.
/// </summary>
public static class AdminApi
{
    public static void MapAdmin(this RouteGroupBuilder api)
    {
        var admin = api.MapGroup("/admin").WithTags("Admin");

        // Open: the steps of signing in (rate limited like the Razor login).
        admin.MapPost("/login", Login).RequireRateLimiting(RateLimits.Login);
        admin.MapPost("/login/code", LoginCode).RequireRateLimiting(RateLimits.Login);
        admin.MapPost("/logout", Logout);

        // Signed-in admin only.
        var secure = admin.MapGroup("").RequireAuthorization();
        secure.MapGet("/me", (HttpContext ctx) => new AdminMe(ctx.User.Identity?.Name ?? ""));
        secure.MapGet("/queue", Queue);
        secure.MapAdminListings();
        secure.MapAdminSite();
        secure.MapAdminTaxonomy();
        secure.MapAdminSecurity();
        secure.MapAdminImport();
        secure.MapPost("/properties/{id:int}/approve", ApproveProperty);
        secure.MapPost("/properties/{id:int}/reject", RejectProperty);
        secure.MapPost("/properties/{id:int}/renew", ApproveProperty);
        secure.MapPost("/properties/{id:int}/close", CloseProperty);
        secure.MapPost("/places/{id:int}/approve", ApprovePlace);
        secure.MapPost("/places/{id:int}/reject", RejectPlace);
        secure.MapPost("/reports/{id:int}/resolve", ResolveReport);
        secure.MapPost("/reports/{id:int}/hide-place", HidePlace);
    }

    // ---------- sign in ----------

    private static async Task<Ok<LoginResult>> Login(LoginBody body, SignInManager<IdentityUser> signIn)
    {
        var result = await signIn.PasswordSignInAsync(TextClean.Line(body.Email), body.Password ?? "", isPersistent: true, lockoutOnFailure: true);
        if (result.Succeeded)
            return TypedResults.Ok(new LoginResult("ok", null));
        if (result.RequiresTwoFactor)
            return TypedResults.Ok(new LoginResult("twoFactor", null));
        return TypedResults.Ok(new LoginResult("error",
            result.IsLockedOut ? "الحساب اتقفل مؤقتاً بسبب محاولات كتير. جرب بعد شوية." : "الإيميل أو كلمة السر غلط."));
    }

    private static async Task<Ok<LoginResult>> LoginCode(LoginCodeBody body, SignInManager<IdentityUser> signIn)
    {
        // The password step leaves a short-lived cookie; without it (expired, or skipped) the visitor starts over.
        if (await signIn.GetTwoFactorAuthenticationUserAsync() is null)
            return TypedResults.Ok(new LoginResult("restart", null));

        var result = body.Recovery
            ? await signIn.TwoFactorRecoveryCodeSignInAsync((body.Code ?? "").Replace(" ", "").Trim())
            : await signIn.TwoFactorAuthenticatorSignInAsync(TwoFactor.CleanCode(body.Code), isPersistent: true, rememberClient: body.Remember);
        if (result.Succeeded)
            return TypedResults.Ok(new LoginResult("ok", null));
        return TypedResults.Ok(new LoginResult("error",
            result.IsLockedOut
                ? "الحساب اتقفل مؤقتاً بسبب محاولات كتير. جرب بعد شوية."
                : body.Recovery ? "كود الاسترجاع غلط أو اتستخدم قبل كده." : "الكود غلط. تأكد إن الوقت على تليفونك مضبوط وجرب كود جديد."));
    }

    private static async Task<NoContent> Logout(SignInManager<IdentityUser> signIn)
    {
        await signIn.SignOutAsync();
        return TypedResults.NoContent();
    }

    // ---------- the review queue ----------

    private static async Task<AdminQueue> Queue(
        AppDbContext db, CityClock clock, FeatureService features, IOptions<SiteOptions> site)
    {
        var now = clock.UtcNow;
        var siteName = site.Value.SiteName;
        var propsOn = features.IsEnabled(Features.Properties);

        var pendingProps = propsOn
            ? await db.PropertiesWithDetails().Where(p => p.Status == ListingStatus.Pending).OrderBy(p => p.CreatedAt).ToListAsync()
            : [];
        var pendingPlaces = await db.Places.AsNoTracking()
            .Include(p => p.Category).Include(p => p.Area).Include(p => p.Images)
            .Where(p => p.Status == ListingStatus.Pending).OrderBy(p => p.CreatedAt).ToListAsync();

        var originalIds = pendingPlaces.Where(p => p.EditOfPlaceId != null).Select(p => p.EditOfPlaceId!.Value).ToList();
        var originals = await db.Places.AsNoTracking().Include(p => p.Category).Include(p => p.Area)
            .Where(p => originalIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);

        var soon = now + ListingRules.ReminderBefore;
        var expiring = propsOn
            ? await db.PropertiesWithDetails()
                .Where(p => p.Status == ListingStatus.Published && p.ExpiresAt != null && p.ExpiresAt > now && p.ExpiresAt <= soon)
                .OrderBy(p => p.ExpiresAt).ToListAsync()
            : [];

        // "Remove my number" requests come first, then newest first.
        var reports = await db.Reports.AsNoTracking().Include(r => r.Place).Include(r => r.Property)
            .Where(r => !r.IsResolved)
            .OrderByDescending(r => r.Message.StartsWith(Report.RemovalPrefix))
            .ThenByDescending(r => r.CreatedAt).Take(50).ToListAsync();

        var publishedProps = propsOn ? await db.Properties.WherePubliclyVisible(now).CountAsync(p => p.Status == ListingStatus.Published) : 0;
        var publishedPlaces = await db.Places.CountAsync(p => p.Status == ListingStatus.Published && p.EditOfPlaceId == null);
        var newSuggestions = await db.Suggestions.CountAsync(s => !s.IsPublic);
        var monthAgo = now.AddDays(-30);
        var closed = propsOn ? await db.Properties.CountAsync(p => p.Status == ListingStatus.Closed && p.ClosedAt > monthAgo) : 0;

        var top = await db.Places.Where(p => p.Status == ListingStatus.Published && p.EditOfPlaceId == null)
            .GroupBy(p => p.Category!.Parent != null ? p.Category.Parent.Name : p.Category!.Name)
            .Select(g => new { g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count).Take(5).ToListAsync();

        return new AdminQueue(
            propsOn,
            new AdminStats(pendingProps.Count + pendingPlaces.Count, publishedProps, publishedPlaces, newSuggestions, closed),
            pendingProps.Select(p =>
            {
                var img = p.Images.OrderBy(i => i.SortOrder).FirstOrDefault();
                return new AdminPendingProperty(
                    p.Id, p.Title, Fmt.Price(p), p.Area?.Name ?? "", p.Images.Count, img is null ? null : ImageStore.ThumbUrl(img.FileName),
                    Fmt.Ago(p.CreatedAt, now), p.AdvertiserName, Phone.Display(p.AdvertiserPhone), p.AdvertiserType == AdvertiserType.Owner,
                    p.AdvertiserType.Ar(), p.Description,
                    Phone.WhatsAppLink(p.AdvertiserPhone,
                        $"السلام عليكم يا {p.AdvertiserName}، معاك {siteName} بخصوص إعلان {p.Title} اللي بعته. ممكن نتأكد من شوية تفاصيل؟"));
            }).ToList(),
            pendingPlaces.Select(p => new AdminPendingPlace(
                p.Id, p.Name, p.EditOfPlaceId is not null, p.Category?.Name ?? "", p.Area?.Name ?? "", Fmt.Ago(p.CreatedAt, now),
                Phone.Display(p.Phone), p.WhatsApp is null ? null : Phone.Display(p.WhatsApp), OpeningHours.Describe(p) ?? "بدون مواعيد",
                p.Description, p.SubmitterName, p.SubmitterPhone is null ? null : Phone.Display(p.SubmitterPhone),
                Phone.WhatsAppLink(p.SubmitterPhone),
                p.EditOfPlaceId is { } oid && originals.TryGetValue(oid, out var o)
                    ? new AdminPlaceSummary(o.Name, Phone.Display(o.Phone), o.Category?.Name ?? "", o.Area?.Name ?? "", OpeningHours.Describe(o) ?? "بدون مواعيد")
                    : null)).ToList(),
            expiring.Select(p => new AdminExpiring(
                p.Id, p.Title, Fmt.Price(p), Fmt.Date(clock.ToLocal(p.ExpiresAt!.Value)),
                Phone.WhatsAppLink(p.AdvertiserPhone,
                    $"السلام عليكم يا {p.AdvertiserName}، إعلان {p.Title} على {siteName} هيخلص يوم {Fmt.Date(clock.ToLocal(p.ExpiresAt!.Value))}. تحب نجدده ولا العقار اتباع/اتأجر؟"),
                p.Purpose.ClosedText(p.Kind), p.AutoDelete)).ToList(),
            reports.Select(r => new AdminReport(
                r.Id, r.IsRemovalRequest, r.PlaceId, r.Place?.Name, r.Place is null ? null : Phone.Display(r.Place.Phone),
                r.PropertyId, r.Property?.Title, Fmt.Ago(r.CreatedAt, now), r.DisplayMessage)).ToList(),
            top.Select(x => new NameCount(x.Key, x.Count)).ToList(),
            site.Value.DefaultPropertyDays);
    }

    // ---------- review actions (same services as the Razor queue) ----------

    private static async Task<Results<NoContent, NotFound>> ApproveProperty(int id, DaysBody? body, Moderation moderation) =>
        await moderation.ApprovePropertyAsync(id, body?.Days) ? TypedResults.NoContent() : TypedResults.NotFound();

    private static async Task<Results<NoContent, NotFound>> RejectProperty(int id, ReasonBody? body, Moderation moderation) =>
        await moderation.RejectPropertyAsync(id, body?.Reason) ? TypedResults.NoContent() : TypedResults.NotFound();

    private static async Task<Results<NoContent, NotFound>> CloseProperty(int id, Moderation moderation) =>
        await moderation.ClosePropertyAsync(id) ? TypedResults.NoContent() : TypedResults.NotFound();

    /// <summary>Publishes a place; for a suggested correction it updates the original, and the answer is the id of the place that now holds the data.</summary>
    private static async Task<Results<Ok<SavedId>, NotFound>> ApprovePlace(int id, Moderation moderation) =>
        await moderation.ApprovePlaceAsync(id) is { } placeId ? TypedResults.Ok(new SavedId(placeId)) : TypedResults.NotFound();

    private static async Task<Results<NoContent, NotFound>> RejectPlace(int id, ReasonBody? body, Moderation moderation) =>
        await moderation.RejectPlaceAsync(id, body?.Reason) ? TypedResults.NoContent() : TypedResults.NotFound();

    private static async Task<Results<NoContent, NotFound>> ResolveReport(int id, AppDbContext db, AdminLog log)
    {
        var r = await db.Reports.FindAsync(id);
        if (r is null)
            return TypedResults.NotFound();
        r.IsResolved = true;
        await db.SaveChangesAsync();
        await log.WriteAsync("report.resolve", r.PlaceId is not null ? "Place" : "Property", r.PlaceId ?? r.PropertyId,
            $"إغلاق بلاغ: {r.DisplayMessage}");
        return TypedResults.NoContent();
    }

    /// <summary>For a "remove my number" request: hides the place right away and closes every open report about it.</summary>
    private static async Task<Results<NoContent, NotFound>> HidePlace(int id, AppDbContext db, Moderation moderation, AdminLog log)
    {
        var r = await db.Reports.FindAsync(id);
        if (r?.PlaceId is not { } placeId)
            return TypedResults.NotFound();

        await moderation.RejectPlaceAsync(placeId, "بناءً على طلب صاحب الرقم");
        var open = await db.Reports.Where(x => x.PlaceId == placeId && !x.IsResolved).ToListAsync();
        foreach (var x in open) x.IsResolved = true;
        await db.SaveChangesAsync();
        await log.WriteAsync("report.remove_number", "Place", placeId, $"إخفاء المكان بناءً على طلب حذف الرقم وإغلاق {open.Count} بلاغ");
        return TypedResults.NoContent();
    }
}
