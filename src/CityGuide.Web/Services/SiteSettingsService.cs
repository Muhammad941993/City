using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CityGuide.Web.Services;

/// <summary>
/// Admin-editable site texts. A saved value replaces the one from appsettings, by updating the shared
/// <see cref="SiteOptions"/> instance that every page already reads, so the change shows up everywhere at once.
/// </summary>
public class SiteSettingsService(IServiceScopeFactory scopes, IOptions<SiteOptions> site)
{
    public const string CityNameKey = "CityName";
    public const string WhatsAppKey = "WhatsApp";
    public const string MaxPropertyPhotosKey = "MaxPropertyPhotos";
    public const string DefaultPropertyDaysKey = "DefaultPropertyDays";
    public const int CityNameMaxLength = 60;
    public const int MaxPhotosLimit = Uploads.MaxPropertyImages; // the hard ceiling the admin cannot raise

    public string CityName => site.Value.CityName;
    public string WhatsApp => site.Value.WhatsApp ?? "";
    public int MaxPropertyPhotos => site.Value.MaxPropertyPhotos;
    public int DefaultPropertyDays => site.Value.DefaultPropertyDays;

    public async Task LoadAsync()
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rows = await db.SiteSettings.AsNoTracking().ToDictionaryAsync(r => r.Key, r => r.Value);
        if (rows.TryGetValue(CityNameKey, out var city) && city.Length > 0)
            site.Value.CityName = city;
        if (rows.TryGetValue(WhatsAppKey, out var wa)) // an empty saved value means "cleared by the admin"
            site.Value.WhatsApp = wa;
        if (rows.TryGetValue(MaxPropertyPhotosKey, out var photos) && int.TryParse(photos, out var p) && p is >= 1 and <= MaxPhotosLimit)
            site.Value.MaxPropertyPhotos = p;
        if (rows.TryGetValue(DefaultPropertyDaysKey, out var days) && int.TryParse(days, out var d) && d is >= ListingRules.MinDays and <= ListingRules.MaxDays)
            site.Value.DefaultPropertyDays = d;
    }

    /// <summary>Saves how many photos one property may have (1 to 10). Returns an error message, or null when saved.</summary>
    public async Task<string?> SetMaxPropertyPhotosAsync(string? value)
    {
        if (!int.TryParse(value?.Trim(), out var n) || n < 1 || n > MaxPhotosLimit)
            return $"اكتب رقم من 1 لـ {MaxPhotosLimit}.";
        await SaveAsync(MaxPropertyPhotosKey, n.ToString());
        site.Value.MaxPropertyPhotos = n;
        return null;
    }

    /// <summary>Saves the default number of days a property stays published. Returns an error message, or null when saved.</summary>
    public async Task<string?> SetDefaultPropertyDaysAsync(string? value)
    {
        if (!int.TryParse(value?.Trim(), out var n) || n < ListingRules.MinDays || n > ListingRules.MaxDays)
            return $"اكتب عدد أيام من {ListingRules.MinDays} لـ {ListingRules.MaxDays}.";
        await SaveAsync(DefaultPropertyDaysKey, n.ToString());
        site.Value.DefaultPropertyDays = n;
        return null;
    }

    /// <summary>Saves the city name. Returns an error message, or null when saved.</summary>
    public async Task<string?> SetCityNameAsync(string? name)
    {
        name = TextClean.Line(name);
        if (string.IsNullOrEmpty(name))
            return "اكتب اسم المدينة.";
        if (name.Length > CityNameMaxLength)
            return $"الاسم طويل (الحد الأقصى {CityNameMaxLength} حرف).";

        await SaveAsync(CityNameKey, name);
        site.Value.CityName = name;
        return null;
    }

    /// <summary>Saves the site's WhatsApp number (empty clears it). Returns an error message, or null when saved.</summary>
    public async Task<string?> SetWhatsAppAsync(string? number)
    {
        var normalized = Phone.Normalize(number);
        if (!string.IsNullOrWhiteSpace(number) && !Phone.IsMobile(normalized))
            return "اكتب رقم موبايل صحيح (زي 01012345678).";

        await SaveAsync(WhatsAppKey, normalized);
        site.Value.WhatsApp = normalized;
        return null;
    }

    private async Task SaveAsync(string key, string value)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var row = await db.SiteSettings.FindAsync(key);
        if (row is null)
            db.SiteSettings.Add(new SiteSetting { Key = key, Value = value });
        else
            row.Value = value;
        await db.SaveChangesAsync();
    }
}
