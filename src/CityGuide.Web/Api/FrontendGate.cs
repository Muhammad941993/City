namespace CityGuide.Web.Api;

/// <summary>Settings for the browser-only frontend (static files on Cloudflare Pages), section "Frontend".</summary>
public class FrontendOptions
{
    /// <summary>
    /// True once the Pages site serves the pages: this app then answers only the API and the files the browser
    /// needs from it (<see cref="ApiHostFilter"/>, decision 041). False keeps the old Razor pages reachable.
    /// </summary>
    public bool ApiOnly { get; set; }
}

/// <summary>
/// Small helpers about the JSON API. The API is open: the visitor's browser calls it directly (CORS names our own site,
/// see <see cref="OriginGuard"/>), and the per-IP rate limits use the real client address of each request. There is no
/// shared secret and no "visitor IP" header any more (they cannot be kept secret inside a browser).
/// </summary>
public static class FrontendGate
{
    public static bool IsApi(PathString path) => path.StartsWithSegments("/api");
}
