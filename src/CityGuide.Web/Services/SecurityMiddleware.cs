using Microsoft.AspNetCore.Http;

namespace CityGuide.Web.Services;

/// <summary>Adds browser security headers to every response (and no-cache headers to the admin area).</summary>
public class SecurityHeadersMiddleware(RequestDelegate next)
{
    // The only inline script on the site (in _Layout.cshtml: marks the page as "JS available").
    // Its SHA-256 is allowed instead of 'unsafe-inline'. If that script's text changes, update this hash.
    public const string InlineScriptHash = "'sha256-Du+OJKJSbdUgz5nrHeWWINvez6XKDDU/tyj/5c2uvwo='";

    // Turnstile (spam check) needs script, frame and connect access to challenges.cloudflare.com; fonts come from Google Fonts.
    public const string ContentSecurityPolicy =
        "default-src 'self'; " +
        $"script-src 'self' {InlineScriptHash} https://challenges.cloudflare.com; " +
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
        "font-src 'self' https://fonts.gstatic.com; " +
        "img-src 'self' data:; " +
        "connect-src 'self' https://challenges.cloudflare.com; " +
        "frame-src https://challenges.cloudflare.com; " +
        "object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    public Task InvokeAsync(HttpContext ctx)
    {
        ctx.Response.OnStarting(() =>
        {
            var h = ctx.Response.Headers;
            h["Content-Security-Policy"] = ContentSecurityPolicy;
            h["X-Content-Type-Options"] = "nosniff";
            h["Referrer-Policy"] = "strict-origin-when-cross-origin";
            h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
            h["X-Frame-Options"] = "DENY";

            // Admin pages and the admin API are private: never cached, never indexed.
            if (ctx.Request.Path.StartsWithSegments("/admin") || ctx.Request.Path.StartsWithSegments(CityGuide.Web.Api.PublicApi.Prefix + "/admin"))
            {
                h.CacheControl = "no-store";
                h["X-Robots-Tag"] = "noindex, nofollow";
            }
            return Task.CompletedTask;
        });
        return next(ctx);
    }
}

/// <summary>
/// Turns away the laziest scrapers: requests with no User-Agent, or with the default User-Agent of a common
/// scraping library. This is easy to bypass on purpose, so it is only one layer next to the rate limits.
/// Search-engine and link-preview bots are always allowed.
/// </summary>
public class BotFilterMiddleware(RequestDelegate next, ILogger<BotFilterMiddleware> logger)
{
    private static readonly string[] Allowed =
    [
        "googlebot", "bingbot", "duckduckbot", "yandex", "baiduspider", "applebot",
        "whatsapp", "facebookexternalhit", "twitterbot", "telegrambot", "linkedinbot", "slackbot", "uptimerobot",
    ];

    private static readonly string[] Blocked =
    [
        "python-requests", "python-urllib", "python-httpx", "aiohttp", "scrapy", "curl/", "wget/", "go-http-client",
        "libwww-perl", "node-fetch", "axios/", "java/", "apache-httpclient",
        "headlesschrome", "phantomjs", "selenium", "puppeteer", "playwright", "mechanize",
    ];

    public static bool IsBlocked(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
            return true;
        var ua = userAgent.ToLowerInvariant();
        if (Allowed.Any(ua.Contains))
            return false;
        return Blocked.Any(ua.Contains);
    }

    public Task InvokeAsync(HttpContext ctx)
    {
        // robots.txt and the sitemap are meant for crawlers; /healthz for uptime monitors (any User-Agent, even curl).
        var path = ctx.Request.Path;
        if (path.StartsWithSegments("/robots.txt") || path.StartsWithSegments("/sitemap.xml") || path.StartsWithSegments(HealthEndpoint.Path)
            || !IsBlocked(ctx.Request.Headers.UserAgent))
            return next(ctx);

        logger.LogInformation("Blocked bot {Ip} UA='{UserAgent}' {Path}", ctx.Connection.RemoteIpAddress, ctx.Request.Headers.UserAgent.ToString(), path);
        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        return ctx.Response.WriteAsync("Forbidden");
    }
}

/// <summary>Refuses to start in production with an unsafe admin password.</summary>
public static class StartupChecks
{
    public const int MinAdminPasswordLength = 12;

    /// <summary>Returns a problem description, or null when the configuration is acceptable.</summary>
    public static string? AdminPasswordProblem(string? password, bool isDevelopment)
    {
        if (isDevelopment || string.IsNullOrWhiteSpace(password))
            return null; // empty = no admin is created from config (an admin may already exist in the database)
        if (password.Length < MinAdminPasswordLength)
            return $"Admin:Password must be at least {MinAdminPasswordLength} characters in production.";
        if (password.Contains("ChangeMe", StringComparison.OrdinalIgnoreCase) || password.Contains("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
            return "Admin:Password still has a placeholder value (ChangeMe...). Set a real password.";
        return null;
    }
}
