using Microsoft.Extensions.Options;

namespace CityGuide.Web.Services;

/// <summary>Settings of the cleanup job, section "Listings".</summary>
public class ListingJobOptions
{
    /// <summary>How often the cleanup runs. Visitors never see an ended property anyway (public queries hide it), so twice a day is enough.</summary>
    public int CleanupEveryHours { get; set; } = 12;
}

/// <summary>Background job that deletes (or marks expired) properties whose time has ended, see <see cref="ListingCleanup"/>.</summary>
public class ExpiryService(IServiceProvider services, IOptions<ListingJobOptions> options, ILogger<ExpiryService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(Math.Max(1, options.Value.CleanupEveryHours)));
        do
        {
            try
            {
                using var scope = services.CreateScope();
                var result = await scope.ServiceProvider.GetRequiredService<ListingCleanup>().RunAsync(DateTime.UtcNow, stoppingToken);
                if (result.Deleted + result.Expired + result.Failed > 0)
                    logger.LogInformation("Listing cleanup: {Deleted} deleted, {Expired} marked expired, {Failed} kept (photos not removed)",
                        result.Deleted, result.Expired, result.Failed);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogError(e, "Expiry job failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
