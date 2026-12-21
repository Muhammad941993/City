using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace CityGuide.Web.Services;

/// <summary>Admin actions that change what visitors see.</summary>
public class Moderation(AppDbContext db, ImageStore images, CityClock clock, AdminLog log,
    Microsoft.Extensions.Options.IOptions<SiteOptions>? site = null)
{
    /// <summary>Publishes or renews a property for <paramref name="days"/> days (the admin's default when null).</summary>
    public async Task<bool> ApprovePropertyAsync(int id, int? days = null)
    {
        var p = await db.Properties.FindAsync(id);
        if (p is null) return false;
        var n = ListingRules.ClampDays(days ?? site?.Value.DefaultPropertyDays ?? ListingRules.DefaultDays);
        ListingRules.Approve(p, clock.UtcNow, n);
        await db.SaveChangesAsync();
        await log.WriteAsync("property.approve", "Property", id, $"نشر / تجديد «{p.Title}» لمدة {n} يوم");
        return true;
    }

    public async Task<bool> RejectPropertyAsync(int id, string? reason)
    {
        var p = await db.Properties.FindAsync(id);
        if (p is null) return false;
        ListingRules.Reject(p, TextClean.Line(reason), clock.UtcNow);
        await db.SaveChangesAsync();
        await log.WriteAsync("property.reject", "Property", id, $"رفض «{p.Title}»" + Why(reason));
        return true;
    }

    public async Task<bool> ClosePropertyAsync(int id)
    {
        var p = await db.Properties.FindAsync(id);
        if (p is null) return false;
        ListingRules.Close(p, clock.UtcNow);
        await db.SaveChangesAsync();
        await log.WriteAsync("property.close", "Property", id, $"إغلاق «{p.Title}»");
        return true;
    }

    public async Task DeletePropertyAsync(int id)
    {
        var p = await db.Properties.Include(x => x.Images).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return;
        var title = p.Title;
        foreach (var img in p.Images) images.Delete(img.FileName);
        db.Properties.Remove(p);
        await db.SaveChangesAsync();
        await log.WriteAsync("property.delete", "Property", id, $"حذف «{title}»");
    }

    private static string Why(string? reason) => string.IsNullOrWhiteSpace(reason) ? "" : $" — السبب: {TextClean.Line(reason)}";

    /// <summary>
    /// Publishes a new place, or — for a suggested correction — copies the suggestion onto the
    /// original place (new photos replace the old ones when any were sent) and removes the suggestion.
    /// </summary>
    public async Task<int?> ApprovePlaceAsync(int id)
    {
        var p = await db.Places.Include(x => x.Images).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return null;
        var now = clock.UtcNow;

        if (p.EditOfPlaceId is not { } originalId)
        {
            p.Status = ListingStatus.Published;
            p.RejectionReason = null;
            p.UpdatedAt = now;
            await db.SaveChangesAsync();
            await log.WriteAsync("place.approve", "Place", p.Id, $"نشر «{p.Name}»");
            return p.Id;
        }

        var original = await db.Places.Include(x => x.Images).FirstOrDefaultAsync(x => x.Id == originalId);
        if (original is null)
        {
            // The original was deleted meanwhile: publish the suggestion as a new place.
            p.EditOfPlaceId = null;
            p.Status = ListingStatus.Published;
            p.UpdatedAt = now;
            await db.SaveChangesAsync();
            await log.WriteAsync("place.approve", "Place", p.Id, $"نشر «{p.Name}» (الأصل اتحذف قبل كده)");
            return p.Id;
        }

        // The suggester's contact belongs to the suggestion, not the place.
        var (submitterName, submitterPhone) = (original.SubmitterName, original.SubmitterPhone);
        PlaceInput.From(p).ApplyTo(original);
        (original.SubmitterName, original.SubmitterPhone) = (submitterName, submitterPhone);
        original.UpdatedAt = now;

        if (p.Images.Count > 0)
        {
            foreach (var img in original.Images) images.Delete(img.FileName);
            original.Images.Clear();
            foreach (var img in p.Images.OrderBy(i => i.SortOrder))
                original.Images.Add(new PlaceImage { FileName = img.FileName, SortOrder = img.SortOrder });
            p.Images.Clear();
        }

        var suggestedName = p.Name;
        db.Places.Remove(p);
        await db.SaveChangesAsync();
        await log.WriteAsync("place.approve_edit", "Place", original.Id, $"اعتماد تعديل مقترح على «{original.Name}» (الاسم المقترح: {suggestedName})");
        return original.Id;
    }

    public async Task<bool> RejectPlaceAsync(int id, string? reason)
    {
        var p = await db.Places.Include(x => x.Images).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return false;

        var wasCorrection = p.EditOfPlaceId is not null;
        if (wasCorrection)
        {
            // A rejected correction has nothing to keep.
            foreach (var img in p.Images) images.Delete(img.FileName);
            db.Places.Remove(p);
        }
        else
        {
            p.Status = ListingStatus.Rejected;
            p.RejectionReason = TextClean.Line(reason) is { Length: > 0 } cleaned ? cleaned : null;
            p.UpdatedAt = clock.UtcNow;
        }
        await db.SaveChangesAsync();
        await log.WriteAsync("place.reject", "Place", wasCorrection ? p.EditOfPlaceId : p.Id,
            (wasCorrection ? $"رفض تعديل مقترح على مكان (الاسم المقترح: {p.Name})" : $"رفض / إخفاء «{p.Name}»") + Why(reason));
        return true;
    }

    public async Task DeletePlaceAsync(int id)
    {
        var p = await db.Places.Include(x => x.Images).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return;
        var name = p.Name;
        var suggestions = await db.Places.Include(x => x.Images).Where(x => x.EditOfPlaceId == id).ToListAsync();
        foreach (var x in suggestions.Append(p))
        {
            foreach (var img in x.Images) images.Delete(img.FileName);
            db.Places.Remove(x);
        }
        await db.SaveChangesAsync();
        await log.WriteAsync("place.delete", "Place", id, $"حذف «{name}»" + (suggestions.Count > 0 ? $" مع {suggestions.Count} تعديل مقترح" : ""));
    }
}
