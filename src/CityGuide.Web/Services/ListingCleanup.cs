using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace CityGuide.Web.Services;

/// <summary>What one cleanup run did.</summary>
public record CleanupResult(int Deleted, int Expired, int Failed);

/// <summary>
/// Ends the life of properties whose time has run out (decision 052). A property whose <c>AutoDelete</c> flag is on is deleted
/// for good, photos first; one with the flag off is only marked expired, for the admin to renew or delete.
/// </summary>
public class ListingCleanup(AppDbContext db, ImageStore images, AdminLog log, ILogger<ListingCleanup> logger)
{
    public async Task<CleanupResult> RunAsync(DateTime nowUtc, CancellationToken ct = default)
    {
        // Published ones whose time ended, and expired ones the admin later switched to auto-delete.
        var due = await db.Properties.Include(p => p.Images)
            .Where(p => p.ExpiresAt != null && p.ExpiresAt <= nowUtc &&
                        (p.Status == ListingStatus.Published || (p.Status == ListingStatus.Expired && p.AutoDelete)))
            .ToListAsync(ct);

        int deleted = 0, failed = 0;
        foreach (var p in due.Where(p => p.AutoDelete).ToList())
        {
            var title = p.Title;
            var id = p.Id;
            // Photos first: if one cannot be removed (R2 down) the listing stays, and the next run tries again,
            // so no photo is ever left behind without its listing.
            var allGone = true;
            foreach (var img in p.Images)
                allGone &= images.Delete(img.FileName);
            if (!allGone)
            {
                failed++;
                logger.LogWarning("Could not remove the photos of property {Id}; it stays until the next cleanup", id);
                continue;
            }

            db.Properties.Remove(p);
            await db.SaveChangesAsync(ct);
            deleted++;
            // No link to the deleted page: target type and id are left out.
            await log.WriteAsync("property.auto_delete", null, null, $"حذف تلقائي لـ «{title}» (#{id}) بعد انتهاء المدة");
        }

        var expired = ListingRules.ExpireDue(due.Where(p => !p.AutoDelete), nowUtc);
        if (expired > 0)
            await db.SaveChangesAsync(ct);

        return new CleanupResult(deleted, expired, failed);
    }
}
