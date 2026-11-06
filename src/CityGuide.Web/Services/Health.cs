using CityGuide.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace CityGuide.Web.Services;

/// <summary>Answers "can the app reach its database?" for /healthz. An interface so tests can simulate an outage.</summary>
public interface IDbHealth
{
    Task<bool> IsUpAsync(CancellationToken ct);
}

public class DbHealth(AppDbContext db, ILogger<DbHealth> logger) : IDbHealth
{
    public async Task<bool> IsUpAsync(CancellationToken ct)
    {
        try
        {
            // Opens a connection and runs a trivial query; false (never an exception) when the database is down.
            return await db.Database.CanConnectAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Health check: database unreachable");
            return false;
        }
    }
}

public static class HealthEndpoint
{
    public const string Path = "/healthz";
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// GET/HEAD /healthz: "ok" (200) when the database answers within 5 seconds, otherwise "unavailable" (503).
    /// No details are ever returned, and the answer is never cached.
    /// </summary>
    public static async Task<IResult> HandleAsync(IDbHealth health, HttpContext ctx)
    {
        ctx.Response.Headers.CacheControl = "no-store";
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
        cts.CancelAfter(Timeout);

        bool up;
        try { up = await health.IsUpAsync(cts.Token); }
        catch (Exception ex)
        {
            // Timeout, client gone, or a checker bug: always "down", never a 500 and never the exception text.
            if (ex is not OperationCanceledException)
                ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Health").LogWarning(ex, "Health check failed");
            up = false;
        }

        return Results.Text(up ? "ok" : "unavailable", "text/plain", statusCode: up ? 200 : 503);
    }
}
