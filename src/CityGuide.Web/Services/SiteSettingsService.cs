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
    public const int CityNameMaxLength = 60;

    public string CityName => site.Value.CityName;
    public string WhatsApp => site.Value.WhatsApp ?? "";

    public async Task LoadAsync()
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rows = await db.SiteSettings.AsNoTracking().ToDictionaryAsync(r => r.Key, r => r.Value);
        if (rows.TryGetValue(CityNameKey, out var city) && city.Length > 0)
            site.Value.CityName = city;
        if (rows.TryGetValue(WhatsAppKey, out var wa)) // an empty saved value means "cleared by the admin"
            site.Value.WhatsApp = wa;
    }

    /// <summary>Saves the city name. Returns an error message, or null when saved.</summary>
    public async Task<string?> SetCityNameAsync(string? name)
    {
        name = name?.Trim();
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
