using CityGuide.Web.Data;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace CityGuide.Web.Api;

// ---------- shapes ----------

public record AdminSuggestionRow(int Id, string Text, bool IsPublic, int Votes, string Ago);

public record AdminSuggestionList(
    string Tab, string Sort, int Page, int Pages, int NewCount, int PublicCount, List<AdminSuggestionRow> Items);

/// <summary><see cref="Action"/> is "publish", "hide" or "delete".</summary>
public record SuggestionBulkBody(string? Action, List<int>? Ids);

/// <summary>The answer to a suggestion action: a short message for the admin (or null when nothing changed).</summary>
public record ActionMessage(string? Message);

public record AdminLogRow(int Id, string DateText, string TimeText, string Admin, string Action, string ActionLabel, string Summary, string? TargetUrl);

public record AdminLogPage(int Page, int Pages, int Total, string? Action, List<AdminLogRow> Items, List<LabelOption> Actions);

public record LabelOption(string Key, string Label);

public record AdminFeature(string Key, string Title, string Description, bool Enabled);

public record AdminSettings(string CityName, int CityNameMaxLength, string WhatsApp, List<AdminFeature> Features,
    int MaxPropertyPhotos, int MaxPropertyPhotosLimit, int DefaultPropertyDays, int MinDays, int MaxDays);

public record ValueBody(string? Value);

public record EnabledBody(bool Enabled);

/// <summary>Admin pages that are plain lists and switches: visitor suggestions, the action log and the site settings (decision 038).</summary>
public static class AdminSiteApi
{
    private const int SuggestionPageSize = 50;
    private const int LogPageSize = 50;

    public static void MapAdminSite(this RouteGroupBuilder secure)
    {
        secure.MapGet("/suggestions", Suggestions);
        secure.MapPost("/suggestions/bulk", BulkSuggestions);
        secure.MapPost("/suggestions/purge-old", PurgeOldSuggestions);
        secure.MapPost("/suggestions/{id:int}/publish", (int id, SuggestionService s) => One(id, () => s.SetPublicAsync([id], true), "تم نشر الاقتراح للزوار."));
        secure.MapPost("/suggestions/{id:int}/hide", (int id, SuggestionService s) => One(id, () => s.SetPublicAsync([id], false), "تم إخفاء الاقتراح."));
        secure.MapPost("/suggestions/{id:int}/delete", (int id, SuggestionService s) => One(id, () => s.DeleteAsync([id]), "تم حذف الاقتراح."));

        secure.MapGet("/log", Log);

        secure.MapGet("/settings", Settings);
        secure.MapPost("/settings/city", SetCity);
        secure.MapPost("/settings/whatsapp", SetWhatsApp);
        secure.MapPost("/settings/max-property-photos", SetMaxPropertyPhotos);
        secure.MapPost("/settings/default-property-days", SetDefaultPropertyDays);
        secure.MapPost("/settings/features/{key}", SetFeature);
    }

    // ---------- suggestions ----------

    private static async Task<AdminSuggestionList> Suggestions(AppDbContext db, CityClock clock, string? tab, string? sort, int? p)
    {
        tab = tab is "public" or "all" ? tab : "new";
        sort = sort == "votes" ? "votes" : "new";

        var newCount = await db.Suggestions.CountAsync(s => !s.IsPublic);
        var publicCount = await db.Suggestions.CountAsync(s => s.IsPublic);

        var q = db.Suggestions.AsNoTracking().AsQueryable();
        if (tab == "new") q = q.Where(s => !s.IsPublic);
        else if (tab == "public") q = q.Where(s => s.IsPublic);

        var total = tab == "new" ? newCount : tab == "public" ? publicCount : newCount + publicCount;
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)SuggestionPageSize));
        var page = Math.Clamp(p ?? 1, 1, pages);

        q = sort == "votes"
            ? q.OrderByDescending(s => s.Votes).ThenByDescending(s => s.CreatedAt)
            : q.OrderByDescending(s => s.CreatedAt);
        var items = await q.Skip((page - 1) * SuggestionPageSize).Take(SuggestionPageSize).ToListAsync();
        var now = clock.UtcNow;
        return new AdminSuggestionList(tab, sort, page, pages, newCount, publicCount,
            items.Select(s => new AdminSuggestionRow(s.Id, s.Text, s.IsPublic, s.Votes, Fmt.Ago(s.CreatedAt, now))).ToList());
    }

    private static async Task<Results<Ok<ActionMessage>, NotFound>> One(int id, Func<Task<int>> act, string message) =>
        await act() > 0 ? TypedResults.Ok(new ActionMessage(message)) : TypedResults.NotFound();

    private static async Task<Results<Ok<ActionMessage>, BadRequest<ActionMessage>>> BulkSuggestions(SuggestionBulkBody body, SuggestionService suggestions)
    {
        if (body.Ids is not { Count: > 0 })
            return TypedResults.BadRequest(new ActionMessage("اختار اقتراحات الأول."));
        var ids = body.Ids.Distinct().Take(500).ToList();
        return body.Action switch
        {
            "publish" => TypedResults.Ok(new ActionMessage($"تم نشر {await suggestions.SetPublicAsync(ids, true)} اقتراح.")),
            "hide" => TypedResults.Ok(new ActionMessage($"تم إخفاء {await suggestions.SetPublicAsync(ids, false)} اقتراح.")),
            "delete" => TypedResults.Ok(new ActionMessage($"تم حذف {await suggestions.DeleteAsync(ids)} اقتراح.")),
            _ => TypedResults.BadRequest(new ActionMessage("إجراء غير معروف.")),
        };
    }

    private static async Task<Ok<ActionMessage>> PurgeOldSuggestions(SuggestionService suggestions, CityClock clock) =>
        TypedResults.Ok(new ActionMessage($"تم حذف {await suggestions.DeleteOldHiddenAsync(clock.UtcNow.AddDays(-30))} اقتراح قديم."));

    // ---------- action log ----------

    private static async Task<AdminLogPage> Log(AppDbContext db, CityClock clock, string? action, int? p)
    {
        var q = db.AdminLog.AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(action)) q = q.Where(l => l.Action == action);

        var total = await q.CountAsync();
        var pages = Math.Max(1, (total + LogPageSize - 1) / LogPageSize);
        var page = Math.Clamp(p ?? 1, 1, pages);
        var items = await q.OrderByDescending(l => l.At).ThenByDescending(l => l.Id)
            .Skip((page - 1) * LogPageSize).Take(LogPageSize).ToListAsync();

        return new AdminLogPage(page, pages, total, string.IsNullOrEmpty(action) ? null : action,
            items.Select(e =>
            {
                var local = clock.ToLocal(e.At);
                return new AdminLogRow(e.Id, Fmt.Date(local), local.ToString("HH:mm"), e.Admin, e.Action, AdminLog.Label(e.Action), e.Summary,
                    AdminLog.TargetUrl(e));
            }).ToList(),
            AdminLog.Labels.Select(l => new LabelOption(l.Key, l.Value)).ToList());
    }

    // ---------- settings ----------

    private static AdminSettings Settings(SiteSettingsService settings, FeatureService features) =>
        new(settings.CityName, SiteSettingsService.CityNameMaxLength, settings.WhatsApp,
            Features.All.Select(f => new AdminFeature(f.Key, f.Title, f.Description, features.IsEnabled(f.Key))).ToList(),
            settings.MaxPropertyPhotos, SiteSettingsService.MaxPhotosLimit, settings.DefaultPropertyDays, CityGuide.Web.Domain.ListingRules.MinDays, CityGuide.Web.Domain.ListingRules.MaxDays);

    private static async Task<Results<Ok<ActionMessage>, BadRequest<ActionMessage>>> SetCity(ValueBody body, SiteSettingsService settings) =>
        await settings.SetCityNameAsync(body.Value) is { } error
            ? TypedResults.BadRequest(new ActionMessage(error))
            : TypedResults.Ok(new ActionMessage("تم حفظ اسم المدينة."));

    private static async Task<Results<Ok<ActionMessage>, BadRequest<ActionMessage>>> SetWhatsApp(ValueBody body, SiteSettingsService settings) =>
        await settings.SetWhatsAppAsync(body.Value) is { } error
            ? TypedResults.BadRequest(new ActionMessage(error))
            : TypedResults.Ok(new ActionMessage("تم حفظ رقم الواتساب."));

    private static async Task<Results<Ok<ActionMessage>, BadRequest<ActionMessage>>> SetMaxPropertyPhotos(ValueBody body, SiteSettingsService settings) =>
        await settings.SetMaxPropertyPhotosAsync(body.Value) is { } error
            ? TypedResults.BadRequest(new ActionMessage(error))
            : TypedResults.Ok(new ActionMessage("تم حفظ أقصى عدد صور للعقار."));

    private static async Task<Results<Ok<ActionMessage>, BadRequest<ActionMessage>>> SetDefaultPropertyDays(ValueBody body, SiteSettingsService settings) =>
        await settings.SetDefaultPropertyDaysAsync(body.Value) is { } error
            ? TypedResults.BadRequest(new ActionMessage(error))
            : TypedResults.Ok(new ActionMessage("تم حفظ مدة نشر العقار."));

    private static async Task<Results<Ok<ActionMessage>, NotFound>> SetFeature(string key, EnabledBody body, FeatureService features)
    {
        var def = Features.All.FirstOrDefault(f => f.Key == key);
        if (def is null)
            return TypedResults.NotFound();
        await features.SetAsync(key, body.Enabled);
        return TypedResults.Ok(new ActionMessage(body.Enabled ? $"تم تشغيل «{def.Title}»." : $"تم إيقاف «{def.Title}»."));
    }
}
