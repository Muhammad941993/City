namespace CityGuide.Web.Api;

/// <summary>
/// When <see cref="FrontendOptions.ApiOnly"/> is on (decision 041), this app answers only the addresses the Pages
/// site's browser code uses: the JSON API, uploaded photos, the sitemap, robots.txt, the manifest and the health check. The old Razor
/// pages and their CSS/JS answer 404, so search engines never find the site twice (once on the API host).
/// On SmarterASP.NET there is no nginx in front to do this, so the app does it itself. Every answer also says
/// "do not index": this host is never a page for people.
/// </summary>
public class ApiHostFilter(RequestDelegate next)
{
    private static readonly string[] AllowedExact = ["/sitemap.xml", "/robots.txt", "/site.webmanifest", Services.HealthEndpoint.Path];

    public static bool IsAllowed(PathString path) =>
        FrontendGate.IsApi(path)
        || path.StartsWithSegments("/uploads")
        || AllowedExact.Any(p => path.Equals(p, StringComparison.OrdinalIgnoreCase));

    public Task InvokeAsync(HttpContext ctx)
    {
        ctx.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        if (IsAllowed(ctx.Request.Path))
            return next(ctx);

        ctx.Response.StatusCode = StatusCodes.Status404NotFound;
        return Task.CompletedTask;
    }
}
