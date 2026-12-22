using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;

namespace CityGuide.Web.Services;

/// <summary>
/// Keeps the answers that every visitor gets the same (home page, directory, districts) for a minute, so a busy site does
/// not ask the database again for each visit (decision 059). Any save to the database empties it, so an approved listing
/// shows at once; the minute only matters for things that change with the clock (a listing's end, "منذ دقيقة").
/// </summary>
public class PublicCache(IMemoryCache cache)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(1);

    private int _version;

    /// <summary>The kept answer, or a fresh one from <paramref name="load"/>.</summary>
    public async Task<T> GetAsync<T>(string key, Func<Task<T>> load) where T : class
    {
        // The version is read BEFORE loading: if a save happens meanwhile, the (possibly old) answer lands under a key nobody reads.
        var versioned = (nameof(PublicCache), key, Volatile.Read(ref _version));
        if (cache.TryGetValue(versioned, out T? kept) && kept is not null)
            return kept;
        var value = await load();
        cache.Set(versioned, value, Lifetime);
        return value;
    }

    public void Clear() => Interlocked.Increment(ref _version);
}

/// <summary>
/// Empties <see cref="PublicCache"/> after every successful save. It does not look at what was saved: saves are rare next
/// to visits, and this way a new screen or table can never be forgotten. (Bulk ExecuteUpdate/ExecuteDelete skip it.)
/// </summary>
public class PublicCacheInterceptor(PublicCache cache) : SaveChangesInterceptor
{
    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        cache.Clear();
        return result;
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        cache.Clear();
        return ValueTask.FromResult(result);
    }
}
