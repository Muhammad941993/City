using System.Collections.Concurrent;
using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace CityGuide.Web.Services;

/// <summary>
/// Every switchable feature. To add one (e.g. restaurants): add a key here, list it in <see cref="All"/>,
/// then wrap its UI in <c>Features.IsEnabled(...)</c> and map its page folders in <see cref="FeatureService.PageFolders"/>.
/// </summary>
public static class Features
{
    public const string Properties = "properties";
    public const string Images = "images";
    public const string Suggestions = "suggestions";

    public sealed record Definition(string Key, string Title, string Description, bool DefaultEnabled);

    public static readonly Definition[] All =
    [
        new(Properties, "العقارات", "صفحات العقارات للبيع والإيجار، وإضافة إعلان عقار، وقسم العقارات في الرئيسية والبحث.", false),
        new(Images, "الصور", "رفع الصور وعرضها على صفحات وكروت المحلات والخدمات.", false),
        new(Suggestions, "اقتراحات الزوار", "صفحة «إيه الميزة الجاية؟» اللي الزوار يقترحوا ويصوتوا فيها، ورابطها في أسفل الموقع.", true),
    ];
}

/// <summary>
/// Singleton cache of the switches stored in the database. Reads are in-memory (safe to call from views);
/// <see cref="SetAsync"/> writes through, so a change applies immediately with no restart.
/// </summary>
public class FeatureService(IServiceScopeFactory scopes)
{
    // Page folders (Razor Pages view paths) that belong to a feature; they return 404 while it is off.
    private static readonly (string Folder, string Key)[] PageFolders =
    [
        ("/Properties", Features.Properties),
        ("/Admin/Properties", Features.Properties),
        ("/Suggestions", Features.Suggestions),
    ];

    private readonly ConcurrentDictionary<string, bool> _state = new();

    public bool IsEnabled(string key) =>
        _state.TryGetValue(key, out var on) ? on : Features.All.FirstOrDefault(f => f.Key == key)?.DefaultEnabled ?? false;

    /// <summary>Loads switches from the database and adds any missing feature with its default.</summary>
    public async Task LoadAsync()
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rows = await db.FeatureSettings.ToListAsync();
        foreach (var f in Features.All.Where(f => rows.All(r => r.Key != f.Key)))
        {
            var row = new FeatureSetting { Key = f.Key, Enabled = f.DefaultEnabled };
            db.FeatureSettings.Add(row);
            rows.Add(row);
        }
        await db.SaveChangesAsync();
        _state.Clear();
        foreach (var r in rows)
            _state[r.Key] = r.Enabled;
    }

    public async Task SetAsync(string key, bool enabled)
    {
        if (Features.All.All(f => f.Key != key))
            return;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = await db.FeatureSettings.FindAsync(key);
        if (row is null)
            db.FeatureSettings.Add(new FeatureSetting { Key = key, Enabled = enabled });
        else
            row.Enabled = enabled;
        await db.SaveChangesAsync();
        _state[key] = enabled;
    }

    /// <summary>The feature that owns a page, or null when the page is not feature-gated.</summary>
    public static string? KeyForPage(string viewPath)
    {
        foreach (var (folder, key) in PageFolders)
            if (viewPath.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase))
                return key;
        return null;
    }
}

/// <summary>Returns 404 for every page that belongs to a switched-off feature.</summary>
public class FeaturePageFilter(FeatureService features) : IPageFilter
{
    public void OnPageHandlerSelected(PageHandlerSelectedContext context) { }

    public void OnPageHandlerExecuting(PageHandlerExecutingContext context)
    {
        var key = FeatureService.KeyForPage(context.ActionDescriptor.ViewEnginePath);
        if (key is not null && !features.IsEnabled(key))
            context.Result = new NotFoundResult();
    }

    public void OnPageHandlerExecuted(PageHandlerExecutedContext context) { }
}
