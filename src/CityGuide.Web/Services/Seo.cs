using System.Text.Json;
using System.Text.Json.Nodes;
using CityGuide.Web.Domain;
using Microsoft.AspNetCore.Http;

namespace CityGuide.Web.Services;

/// <summary>Search-engine helpers: canonical addresses and structured data (JSON-LD).</summary>
public static class Seo
{
    // Query parameters that only track where a visitor came from; they never change the page.
    private static readonly string[] TrackingExact = ["fbclid", "gclid", "dclid", "msclkid", "yclid", "igshid", "mc_cid", "mc_eid", "_ga", "ref_src"];

    public static string BaseUrl(SiteOptions site, HttpRequest request) =>
        string.IsNullOrEmpty(site.BaseUrl) ? $"{request.Scheme}://{request.Host}" : site.BaseUrl.TrimEnd('/');

    private static bool IsTracking(string key) =>
        key.StartsWith("utm_", StringComparison.OrdinalIgnoreCase) || TrackingExact.Contains(key, StringComparer.OrdinalIgnoreCase);

    /// <summary>The page's own address, without tracking parameters (other parameters such as ?purpose=Rent are kept).</summary>
    public static string Canonical(string baseUrl, PathString path, IQueryCollection query)
    {
        var kept = query.Where(q => !IsTracking(q.Key))
            .SelectMany(q => q.Value.Select(v => $"{Uri.EscapeDataString(q.Key)}={Uri.EscapeDataString(v ?? "")}"))
            .ToList();
        return baseUrl + path + (kept.Count > 0 ? "?" + string.Join("&", kept) : "");
    }

    /// <summary>"+201012345678" for mobiles and landlines; short codes (123) stay as they are.</summary>
    public static string InternationalPhone(string phone)
    {
        var n = Phone.Normalize(phone);
        return n.Length >= 8 && n.StartsWith('0') ? "+20" + n[1..] : n;
    }

    private static string Serialize(JsonNode node) => node.ToJsonString(new JsonSerializerOptions { WriteIndented = false });

    /// <summary>
    /// schema.org LocalBusiness for a place page. The default JSON encoder escapes &lt; &gt; &amp; and quotes,
    /// so a place name can never close the surrounding script tag.
    /// </summary>
    public static string PlaceJsonLd(Place p, string baseUrl, string? areaName, string? imageUrl)
    {
        var o = new JsonObject
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "LocalBusiness",
            ["name"] = p.Name,
            ["url"] = $"{baseUrl}/places/{p.Id}",
            ["telephone"] = InternationalPhone(p.Phone),
        };
        if (!string.IsNullOrWhiteSpace(p.Description)) o["description"] = p.Description;
        if (imageUrl is not null) o["image"] = baseUrl + imageUrl;
        if (p.MapUrl is not null) o["hasMap"] = p.MapUrl;

        var address = new JsonObject { ["@type"] = "PostalAddress", ["addressCountry"] = "EG" };
        if (!string.IsNullOrWhiteSpace(p.Address)) address["streetAddress"] = p.Address;
        if (!string.IsNullOrWhiteSpace(areaName)) address["addressLocality"] = areaName;
        o["address"] = address;
        if (!string.IsNullOrWhiteSpace(areaName)) o["areaServed"] = areaName;

        string? opens = null, closes = null;
        if (p.Is24Hours) { opens = "00:00"; closes = "23:59"; }
        else if (p.OpensAt is { } a && p.ClosesAt is { } b) { opens = a.ToString("HH:mm"); closes = b.ToString("HH:mm"); }
        if (opens is not null)
        {
            var days = new JsonArray();
            foreach (var d in new[] { DayOfWeek.Saturday, DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday })
                if (p.WeeklyDayOff != d) days.Add(d.ToString());
            o["openingHoursSpecification"] = new JsonObject
            {
                ["@type"] = "OpeningHoursSpecification",
                ["dayOfWeek"] = days,
                ["opens"] = opens,
                ["closes"] = closes,
            };
        }
        return Serialize(o);
    }

    public static string WebSiteJsonLd(string siteName, string baseUrl) => Serialize(new JsonObject
    {
        ["@context"] = "https://schema.org",
        ["@type"] = "WebSite",
        ["name"] = siteName,
        ["url"] = baseUrl + "/",
        ["inLanguage"] = "ar",
    });
}
