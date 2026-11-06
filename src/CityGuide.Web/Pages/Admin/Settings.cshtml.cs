using CityGuide.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CityGuide.Web.Pages.Admin;

/// <summary>Site name and feature switches that the admin can change without a deploy (see <see cref="Features"/>).</summary>
public class SettingsModel(FeatureService features, SiteSettingsService settings) : PageModel
{
    [TempData] public string? Flash { get; set; }
    [TempData] public string? Error { get; set; }

    public string CityName => settings.CityName;
    public int CityNameMaxLength => SiteSettingsService.CityNameMaxLength;
    public string WhatsApp => settings.WhatsApp;

    public bool IsOn(string key) => features.IsEnabled(key);

    public async Task<IActionResult> OnPostAsync(string key, bool enabled)
    {
        var def = Features.All.FirstOrDefault(f => f.Key == key);
        if (def is null)
            return NotFound();
        await features.SetAsync(key, enabled);
        Flash = enabled ? $"تم تشغيل «{def.Title}»." : $"تم إيقاف «{def.Title}».";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostWhatsAppAsync(string? whatsApp)
    {
        var error = await settings.SetWhatsAppAsync(whatsApp);
        if (error is null) Flash = "تم حفظ رقم الواتساب.";
        else Error = error;
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostCityAsync(string? cityName)
    {
        var error = await settings.SetCityNameAsync(cityName);
        if (error is null) Flash = "تم حفظ اسم المدينة.";
        else Error = error;
        return RedirectToPage();
    }
}
