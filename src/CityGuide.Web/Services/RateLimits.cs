using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;

namespace CityGuide.Web.Services;

/// <summary>
/// Request limits per visitor IP, read from the "RateLimits" config section so they can be tuned in production
/// without a code change. Keep them generous: many mobile users share one public IP (carrier NAT).
/// </summary>
public class RateLimitOptions
{
    /// <summary>All page requests together (static files and images are not counted).</summary>
    public int GlobalPerMinute { get; set; } = 100;

    /// <summary>Pages that list many phone numbers: /directory and /directory/{slug}.</summary>
    public int DirectoryPerMinute { get; set; } = 40;

    public int SearchPerMinute { get; set; } = 20;

    /// <summary>POSTs to the admin login, per 10 minutes.</summary>
    public int LoginPer10Minutes { get; set; } = 8;

    /// <summary>Public forms: add a place, add a property, report a problem.</summary>
    public int SubmitPerHour { get; set; } = 10;

    public int SuggestionAddPerHour { get; set; } = 5;
    public int SuggestionVotePerHour { get; set; } = 60;
}

public static class RateLimits
{
    public const string Directory = "directory";
    public const string Search = "search";
    public const string Login = "login";
    public const string Submit = "submit";
    public const string Suggestions = "suggestions";

    private static string Ip(HttpContext ctx) => ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static FixedWindowRateLimiterOptions Window(int permits, TimeSpan window) =>
        new() { PermitLimit = Math.Max(1, permits), Window = window, QueueLimit = 0 };

    public static void Configure(RateLimiterOptions o, RateLimitOptions limits)
    {
        o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

        // Everything (except static files, which are served earlier in the pipeline): one bucket per IP.
        // The health check is never limited: a monitor that gets a 429 would report a false outage.
        o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
            ctx.Request.Path.Equals(HealthEndpoint.Path, StringComparison.OrdinalIgnoreCase)
                ? RateLimitPartition.GetNoLimiter("health")
                : RateLimitPartition.GetFixedWindowLimiter(Ip(ctx), _ => Window(limits.GlobalPerMinute, TimeSpan.FromMinutes(1))));

        // Listing and search pages: every request counts.
        o.AddPolicy(Directory, ctx => RateLimitPartition.GetFixedWindowLimiter($"dir:{Ip(ctx)}", _ => Window(limits.DirectoryPerMinute, TimeSpan.FromMinutes(1))));
        o.AddPolicy(Search, ctx => RateLimitPartition.GetFixedWindowLimiter($"search:{Ip(ctx)}", _ => Window(limits.SearchPerMinute, TimeSpan.FromMinutes(1))));

        // Forms: only POSTs count, reading the page is never limited by these policies.
        o.AddPolicy(Login, ctx => PostOnly(ctx, "login", limits.LoginPer10Minutes, TimeSpan.FromMinutes(10)));
        o.AddPolicy(Submit, ctx => PostOnly(ctx, "submit", limits.SubmitPerHour, TimeSpan.FromHours(1)));
        o.AddPolicy(Suggestions, ctx =>
        {
            // Razor page: ?handler=Add. JSON API: POST /api/v1/suggestions adds, POST /api/v1/suggestions/{id}/vote votes.
            var adding = string.Equals(ctx.Request.Query["handler"], "Add", StringComparison.OrdinalIgnoreCase)
                || (ctx.Request.Path.StartsWithSegments("/api") && !ctx.Request.Path.Value!.EndsWith("/vote", StringComparison.OrdinalIgnoreCase));
            return PostOnly(ctx, adding ? "sugg-add" : "sugg-vote",
                adding ? limits.SuggestionAddPerHour : limits.SuggestionVotePerHour, TimeSpan.FromHours(1));
        });

        o.OnRejected = async (context, token) =>
        {
            var http = context.HttpContext;
            if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry))
                http.Response.Headers.RetryAfter = ((int)Math.Ceiling(retry.TotalSeconds)).ToString();

            http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("RateLimit")
                .LogWarning("429 {Method} {Path} from {Ip}", http.Request.Method, http.Request.Path, Ip(http));

            if (CityGuide.Web.Api.FrontendGate.IsApi(http.Request.Path))
            {
                await http.Response.WriteAsJsonAsync(new { status = 429, title = "Too many requests" }, token);
                return;
            }

            http.Response.ContentType = "text/html; charset=utf-8";
            await http.Response.WriteAsync(
                "<!doctype html><html lang=\"ar\" dir=\"rtl\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">" +
                "<title>طلبات كتير</title><body style=\"font-family:sans-serif;text-align:center;padding:48px 16px\">" +
                "<h1>طلبات كتير في وقت قصير</h1><p>استنى شوية وجرّب تاني.</p><p><a href=\"/\">الرئيسية</a></p></body></html>", token);
        };
    }

    private static RateLimitPartition<string> PostOnly(HttpContext ctx, string name, int permits, TimeSpan window) =>
        HttpMethods.IsPost(ctx.Request.Method)
            ? RateLimitPartition.GetFixedWindowLimiter($"{name}:{Ip(ctx)}", _ => Window(permits, window))
            : RateLimitPartition.GetNoLimiter("get");
}
