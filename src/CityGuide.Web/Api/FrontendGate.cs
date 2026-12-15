using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace CityGuide.Web.Api;

/// <summary>Settings for the separate frontend (the Cloudflare Worker that renders the pages), section "Frontend".</summary>
public class FrontendOptions
{
    /// <summary>
    /// Shared secret the frontend sends in <see cref="FrontendGate.KeyHeader"/>. Empty = the JSON API is switched off
    /// in production (in Development it then answers without a key, for local work).
    /// </summary>
    public string? Secret { get; set; }

    /// <summary>
    /// True once the Worker serves the pages: this app then answers only the API and the files the Worker passes
    /// through (<see cref="ApiHostFilter"/>, decision 041). False keeps the old Razor pages reachable.
    /// </summary>
    public bool ApiOnly { get; set; }

    public const int MinSecretLength = 32;
}

/// <summary>
/// Guards <c>/api</c> and restores the visitor's real IP for requests from our own frontend.
/// <para>
/// The frontend (a Cloudflare Worker) calls the API from Cloudflare's network, so without help every visitor would
/// share one Cloudflare address and the per-IP rate limits would hit everyone together. The Worker therefore sends
/// the visitor's IP in <see cref="VisitorIpHeader"/>, and the API believes it only when the request also carries the
/// shared secret. Anyone else calling <c>/api</c> directly gets 403, so the JSON API cannot be used to copy the
/// directory faster than the pages allow.
/// </para>
/// Runs after the forwarded-headers middleware (nginx) and before the bot filter and the rate limiter.
/// </summary>
public class FrontendGate(RequestDelegate next, Microsoft.Extensions.Options.IOptions<FrontendOptions> options,
    IHostEnvironment env, ILogger<FrontendGate> logger)
{
    public const string KeyHeader = "X-Frontend-Key";
    public const string VisitorIpHeader = "X-Visitor-IP";

    private readonly byte[]? _secret = options.Value.Secret is { Length: > 0 } s ? Encoding.UTF8.GetBytes(s) : null;

    public static bool IsApi(PathString path) => path.StartsWithSegments("/api");

    public async Task InvokeAsync(HttpContext ctx)
    {
        var trusted = _secret is not null && KeyMatches(ctx.Request.Headers[KeyHeader].ToString());

        if (trusted && IPAddress.TryParse(ctx.Request.Headers[VisitorIpHeader].ToString().Trim(), out var visitor))
            ctx.Connection.RemoteIpAddress = visitor;

        // Never pass the secret further (logs, exception pages).
        ctx.Request.Headers.Remove(KeyHeader);

        if (IsApi(ctx.Request.Path) && !trusted)
        {
            if (_secret is null && env.IsDevelopment())
            {
                await next(ctx); // local development without a key: open, no IP override
                return;
            }

            // No key configured in production: the API does not exist yet. Wrong or missing key: refused.
            var status = _secret is null ? StatusCodes.Status404NotFound : StatusCodes.Status403Forbidden;
            if (_secret is not null)
                logger.LogWarning("API call without a valid frontend key from {Ip} {Path}", ctx.Connection.RemoteIpAddress, ctx.Request.Path);
            ctx.Response.StatusCode = status;
            await ctx.Response.WriteAsJsonAsync(new { status, title = status == 404 ? "Not found" : "Forbidden" });
            return;
        }

        await next(ctx);
    }

    private bool KeyMatches(string given)
    {
        if (given.Length == 0)
            return false;
        // Same-length comparison in constant time, so the response time does not reveal how much of the key was right.
        var a = SHA256.HashData(Encoding.UTF8.GetBytes(given));
        var b = SHA256.HashData(_secret!);
        return CryptographicOperations.FixedTimeEquals(a, b);
    }

    /// <summary>Refuses to start in production with a short frontend secret. Null when acceptable.</summary>
    public static string? SecretProblem(string? secret, bool isDevelopment)
    {
        if (isDevelopment || string.IsNullOrEmpty(secret))
            return null;
        return secret.Length < FrontendOptions.MinSecretLength
            ? $"Frontend:Secret must be at least {FrontendOptions.MinSecretLength} characters (generate one with: openssl rand -hex 32)."
            : null;
    }
}
