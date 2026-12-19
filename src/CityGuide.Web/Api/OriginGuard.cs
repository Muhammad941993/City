namespace CityGuide.Web.Api;

/// <summary>
/// Cross-site request guard for the JSON API (decision: browser-only frontend).
/// <para>
/// The admin and vote cookies are <c>SameSite=None</c> so the browser can send them from the Pages site to this API.
/// That also means any other website could make a visitor's browser send a POST here. So a state-changing request
/// (POST/PUT/PATCH/DELETE) on <c>/api</c> must name one of our own sites in its <c>Origin</c> header
/// (<c>Cors:AllowedOrigins</c>). A request without <c>Origin</c> (curl, scripts) passes only when it carries no admin
/// cookie, since such a request cannot be a forged browser request riding on someone's login.
/// </para>
/// </summary>
public class OriginGuard(RequestDelegate next, IConfiguration config)
{
    public const string AdminCookie = "cg.admin";

    private readonly HashSet<string> _allowed = new(
        (config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? []).Select(o => o.TrimEnd('/')),
        StringComparer.OrdinalIgnoreCase);

    private static bool ChangesState(string method) =>
        HttpMethods.IsPost(method) || HttpMethods.IsPut(method) || HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method);

    public async Task InvokeAsync(HttpContext ctx)
    {
        if (FrontendGate.IsApi(ctx.Request.Path) && ChangesState(ctx.Request.Method) && !IsAllowed(ctx.Request))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            await ctx.Response.WriteAsJsonAsync(new { status = 403, title = "Forbidden" });
            return;
        }
        await next(ctx);
    }

    private bool IsAllowed(HttpRequest request)
    {
        var origin = request.Headers.Origin.ToString();
        if (origin.Length == 0)
            return !request.Cookies.ContainsKey(AdminCookie);
        return _allowed.Contains(origin.TrimEnd('/'));
    }
}

/// <summary>
/// Cookie settings for the browser-only frontend, which lives on another site than this API, so the browser only
/// sends our cookies cross-site when they are <c>SameSite=None; Secure</c>. <c>Cookies:CrossSite</c> overrides the
/// default (on in production; off in Development, where the frontend and API share "localhost" and plain http works).
/// </summary>
public static class CrossSiteCookies
{
    public static bool Enabled(IConfiguration config, IHostEnvironment env) =>
        config.GetValue("Cookies:CrossSite", !env.IsDevelopment());

    public static SameSiteMode SameSite(IConfiguration config, IHostEnvironment env) =>
        Enabled(config, env) ? SameSiteMode.None : SameSiteMode.Lax;

    public static CookieOptions Options(IConfiguration config, IHostEnvironment env, DateTimeOffset expires) => new()
    {
        HttpOnly = true,
        Secure = !env.IsDevelopment() || Enabled(config, env),
        SameSite = SameSite(config, env),
        Expires = expires,
        Path = "/",
    };
}
