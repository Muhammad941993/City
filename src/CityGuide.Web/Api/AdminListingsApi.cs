using System.Globalization;
using Microsoft.Extensions.Options;
using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace CityGuide.Web.Api;

// ---------- shapes ----------

public record AdminImageRef(int Id, string ThumbUrl);

public record AdminPlaceRow(int Id, string Name, string Area, string Category, string PhoneDisplay, string StatusText, bool IsVerified, string UpdatedText);

/// <summary>All fields of a place, including the private ones (who submitted it). Times are "HH:mm", the day off a .NET day name.</summary>
public record AdminPlaceForm(
    string Name, int CategoryId, int AreaId, string Phone, string? WhatsApp, string? Address, string? MapUrl, string? Description,
    bool Is24Hours, string? OpensAt, string? ClosesAt, string? WeeklyDayOff, string? SubmitterName, string? SubmitterPhone);

public record AdminPlaceDetail(
    int Id, AdminPlaceForm Form, string Status, string StatusText, string? RejectionReason, string UpdatedText, int? EditOfId,
    bool IsVerified, List<AdminImageRef> Images);

public record AdminPropertyRow(
    int Id, string Title, string Area, string PriceText, string AdvertiserName, string AdvertiserText, string PhoneDisplay,
    string StatusText, bool IsVerified, bool IsFeatured, string ExpiresText);

/// <summary>All fields of a property; enums are sent by name ("Sale", "Apartment", "Owner", "Full").</summary>
public record AdminPropertyForm(
    string Purpose, string Type, decimal Price, int Size, int AreaId, int? Rooms, int? Bathrooms, int? Floor, string? Finishing,
    string? Description, string? MapUrl, string AdvertiserName, string AdvertiserPhone, string AdvertiserType, string Kind);

public record AdminPropertyDetail(
    int Id, AdminPropertyForm Form, string Status, string StatusText, string? RejectionReason, string? PublishedText, string? ExpiresText,
    bool IsPubliclyVisible, bool IsVerified, bool IsFeatured, string ClosedText, List<AdminImageRef> Images,
    bool AutoDelete, int DefaultDays, int MaxImages);

public record SavedId(int Id);

/// <summary>
/// Admin: manage places and properties (list, open, create, edit, photos, badges, delete). Same rules and messages as the
/// Razor admin pages: the forms use <see cref="PlaceInput"/> / <see cref="PropertyInput"/>, deletes go through
/// <see cref="Moderation"/>, and every change is written to the admin log. Decision 036.
/// </summary>
public static class AdminListingsApi
{
    public static void MapAdminListings(this RouteGroupBuilder secure)
    {
        secure.MapGet("/places", Places);
        secure.MapGet("/places/{id:int}", PlaceDetail);
        secure.MapPost("/places", SavePlace).DisableAntiforgery();
        secure.MapPost("/places/{id:int}", SavePlace).DisableAntiforgery();
        secure.MapPost("/places/{id:int}/toggle-verified", ToggleVerified);
        secure.MapPost("/places/{id:int}/images/{imageId:int}/delete", DeletePlaceImage);
        secure.MapPost("/places/{id:int}/delete", DeletePlace);

        secure.MapGet("/properties", Properties);
        secure.MapGet("/properties/{id:int}", PropertyDetail);
        secure.MapPost("/properties", SaveProperty).DisableAntiforgery();
        secure.MapPost("/properties/{id:int}", SaveProperty).DisableAntiforgery();
        secure.MapPost("/properties/{id:int}/toggle/{flag}", ToggleFlag);
        secure.MapPost("/properties/{id:int}/images/{imageId:int}/delete", DeletePropertyImage);
        secure.MapPost("/properties/{id:int}/delete", DeleteProperty);
    }

    private static string Hhmm(TimeOnly? t) => t?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? "";

    // ---------- places ----------

    private static async Task<List<AdminPlaceRow>> Places(string? q, int? category, string? status, AppDbContext db, CityClock clock)
    {
        var query = db.Places.AsNoTracking().Include(p => p.Category).Include(p => p.Area).Where(p => p.EditOfPlaceId == null);
        if (Enum.TryParse<ListingStatus>(status, out var s) && Enum.IsDefined(s)) query = query.Where(p => p.Status == s);
        if (category is { } c) query = query.Where(p => p.CategoryId == c || p.Category!.ParentId == c);
        foreach (var t in Queries.Terms(q))
        {
            var digits = Phone.Normalize(t);
            query = query.Where(p => p.Name.Contains(t) || (digits.Length >= 3 && p.Phone.Contains(digits)));
        }
        var items = await query.OrderBy(p => p.Name).Take(300).ToListAsync();
        return items.Select(p => new AdminPlaceRow(
            p.Id, p.Name, p.Area?.Name ?? "", p.Category?.Name ?? "", Phone.Display(p.Phone), p.Status.Ar(), p.IsVerified,
            Fmt.Date(clock.ToLocal(p.UpdatedAt)))).ToList();
    }

    private static async Task<Results<Ok<AdminPlaceDetail>, NotFound>> PlaceDetail(int id, AppDbContext db, CityClock clock)
    {
        var p = await db.Places.AsNoTracking().Include(x => x.Images).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null)
            return TypedResults.NotFound();
        return TypedResults.Ok(new AdminPlaceDetail(
            p.Id,
            new AdminPlaceForm(p.Name, p.CategoryId, p.AreaId, p.Phone, p.WhatsApp, p.Address, p.MapUrl, p.Description, p.Is24Hours,
                Hhmm(p.OpensAt), Hhmm(p.ClosesAt), p.WeeklyDayOff?.ToString(), p.SubmitterName, p.SubmitterPhone),
            p.Status.ToString(), p.Status.Ar(), p.RejectionReason, Fmt.Date(clock.ToLocal(p.UpdatedAt)), p.EditOfPlaceId, p.IsVerified,
            p.Images.OrderBy(i => i.SortOrder).Select(i => new AdminImageRef(i.Id, ImageStore.ThumbUrl(i.FileName))).ToList()));
    }

    /// <summary>Create (no id; published at once) or edit a place, with new photos added to the ones it has.</summary>
    private static async Task<Results<Ok<SavedId>, BadRequest<FormError>, NotFound>> SavePlace(
        int? id, HttpContext ctx, AppDbContext db, ImageStore images, CityClock clock, FeatureService features, AdminLog log)
    {
        FormsApi.LimitBody(ctx, 60);
        var form = await FormsApi.ReadFormAsync(ctx);
        if (form is null)
            return TypedResults.BadRequest(new FormError("البيانات مش مفهومة.", []));

        Place? p = null;
        if (id is not null)
        {
            p = await db.Places.Include(x => x.Images).FirstOrDefaultAsync(x => x.Id == id);
            if (p is null)
                return TypedResults.NotFound();
        }

        var input = FormsApi.ReadPlace(form);
        var errors = FormsApi.Validate(input);
        if (input.CategoryId is { } c && !await db.Categories.AnyAsync(x => x.Id == c))
            errors["categoryId"] = "اختار التصنيف";
        if (input.AreaId is { } a && !await db.Areas.AnyAsync(x => x.Id == a))
            errors["areaId"] = "اختار المنطقة";
        if (errors.Count > 0)
            return TypedResults.BadRequest(new FormError(null, errors));

        var files = features.IsEnabled(Features.Images) ? form.Files : null;
        var (saved, imageError) = await FormsApi.SaveImagesAsync(images, files, Math.Max(0, Uploads.MaxPlaceImages - (p?.Images.Count ?? 0)));
        if (imageError is not null)
            return TypedResults.BadRequest(new FormError(null, new() { ["images"] = imageError }));

        var now = clock.UtcNow;
        var isNew = p is null;
        if (p is null)
        {
            p = new Place { CreatedAt = now, Status = ListingStatus.Published };
            db.Places.Add(p);
        }
        input.ApplyTo(p);
        p.UpdatedAt = now;
        var order = p.Images.Count == 0 ? 0 : p.Images.Max(i => i.SortOrder) + 1;
        foreach (var name in saved)
            p.Images.Add(new PlaceImage { FileName = name, SortOrder = order++ });
        await db.SaveChangesAsync();
        await log.WriteAsync(isNew ? "place.create" : "place.edit", "Place", p.Id, $"{(isNew ? "إضافة" : "تعديل")} «{p.Name}»");
        return TypedResults.Ok(new SavedId(p.Id));
    }

    private static async Task<Results<NoContent, NotFound>> ToggleVerified(int id, AppDbContext db, AdminLog log)
    {
        var p = await db.Places.FindAsync(id);
        if (p is null)
            return TypedResults.NotFound();
        p.IsVerified = !p.IsVerified;
        await db.SaveChangesAsync();
        await log.WriteAsync("place.verify", "Place", id, $"{(p.IsVerified ? "توثيق" : "إلغاء توثيق")} «{p.Name}»");
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> DeletePlaceImage(int id, int imageId, AppDbContext db, ImageStore images)
    {
        var img = await db.PlaceImages.FirstOrDefaultAsync(i => i.Id == imageId && i.PlaceId == id);
        if (img is not null)
        {
            images.Delete(img.FileName);
            db.PlaceImages.Remove(img);
            await db.SaveChangesAsync();
        }
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> DeletePlace(int id, Moderation moderation)
    {
        await moderation.DeletePlaceAsync(id);
        return TypedResults.NoContent();
    }

    // ---------- properties ----------

    private static async Task<Results<Ok<List<AdminPropertyRow>>, NotFound>> Properties(
        string? q, string? status, AppDbContext db, CityClock clock, FeatureService features)
    {
        if (!features.IsEnabled(Features.Properties))
            return TypedResults.NotFound();
        var query = db.PropertiesWithDetails();
        if (Enum.TryParse<ListingStatus>(status, out var s) && Enum.IsDefined(s)) query = query.Where(p => p.Status == s);
        foreach (var t in Queries.Terms(q))
        {
            var digits = Phone.Normalize(t);
            query = query.Where(p => p.AdvertiserName.Contains(t) || p.Area!.Name.Contains(t) ||
                                     (p.Description != null && p.Description.Contains(t)) ||
                                     (digits.Length >= 4 && p.AdvertiserPhone.Contains(digits)) ||
                                     p.Id.ToString() == t);
        }
        var items = await query.OrderByDescending(p => p.UpdatedAt).Take(200).ToListAsync();
        return TypedResults.Ok(items.Select(p => new AdminPropertyRow(
            p.Id, p.Title, p.Area?.Name ?? "", Fmt.Price(p), p.AdvertiserName, p.AdvertiserType.Ar(), Phone.Display(p.AdvertiserPhone),
            p.Status.Ar(), p.IsVerified, p.IsFeatured, p.ExpiresAt is { } e ? Fmt.Date(clock.ToLocal(e)) : "—")).ToList());
    }

    private static async Task<Results<Ok<AdminPropertyDetail>, NotFound>> PropertyDetail(int id, AppDbContext db, CityClock clock, FeatureService features, IOptions<SiteOptions> site)
    {
        if (!features.IsEnabled(Features.Properties))
            return TypedResults.NotFound();
        var p = await db.PropertiesWithDetails().FirstOrDefaultAsync(x => x.Id == id);
        if (p is null)
            return TypedResults.NotFound();
        return TypedResults.Ok(new AdminPropertyDetail(
            p.Id,
            new AdminPropertyForm(p.Purpose.ToString(), p.Type.ToString(), p.Price, p.Size, p.AreaId, p.Rooms, p.Bathrooms, p.Floor,
                p.Finishing?.ToString(), p.Description, p.MapUrl, p.AdvertiserName, p.AdvertiserPhone, p.AdvertiserType.ToString(), p.Kind.ToString()),
            p.Status.ToString(), p.Status.Ar(), p.RejectionReason,
            p.PublishedAt is { } pub ? Fmt.Date(clock.ToLocal(pub)) : null, p.ExpiresAt is { } exp ? Fmt.Date(clock.ToLocal(exp)) : null,
            ListingRules.IsPubliclyVisible(p, clock.UtcNow), p.IsVerified, p.IsFeatured, p.Purpose.ClosedText(p.Kind),
            p.Images.OrderBy(i => i.SortOrder).Select(i => new AdminImageRef(i.Id, ImageStore.ThumbUrl(i.FileName))).ToList(),
            p.AutoDelete, site.Value.DefaultPropertyDays, site.Value.MaxPropertyPhotos));
    }

    /// <summary>Create (no id; waiting for review unless <c>publish</c>) or edit a property, with new photos added to its own.</summary>
    private static async Task<Results<Ok<SavedId>, BadRequest<FormError>, NotFound>> SaveProperty(
        int? id, HttpContext ctx, AppDbContext db, ImageStore images, CityClock clock, FeatureService features, AdminLog log,
        IOptions<SiteOptions> site)
    {
        if (!features.IsEnabled(Features.Properties))
            return TypedResults.NotFound();
        FormsApi.LimitBody(ctx, 100);
        var form = await FormsApi.ReadFormAsync(ctx);
        if (form is null)
            return TypedResults.BadRequest(new FormError("البيانات مش مفهومة.", []));

        Property? p = null;
        if (id is not null)
        {
            p = await db.Properties.Include(x => x.Images).FirstOrDefaultAsync(x => x.Id == id);
            if (p is null)
                return TypedResults.NotFound();
        }

        var input = FormsApi.ReadProperty(form);
        var errors = FormsApi.Validate(input);
        if (input.AreaId is { } a && !await db.Areas.AnyAsync(x => x.Id == a))
            errors["areaId"] = "اختار المنطقة";
        if (errors.Count > 0)
            return TypedResults.BadRequest(new FormError(null, errors));

        var (saved, imageError) = await FormsApi.SaveImagesAsync(images, form.Files, Math.Max(0, site.Value.MaxPropertyPhotos - (p?.Images.Count ?? 0)));
        if (imageError is not null)
            return TypedResults.BadRequest(new FormError(null, new() { ["images"] = imageError }));

        var now = clock.UtcNow;
        var isNew = p is null;
        var publish = FormsApi.Bool(form, "publish");
        // "days": how long the property stays published, counted from now (empty = the admin's default for a new publish, no change otherwise).
        int? days = int.TryParse(FormsApi.Text(form, "days")?.Trim(), out var d) ? ListingRules.ClampDays(d) : null;
        if (p is null)
        {
            p = new Property { CreatedAt = now, Status = ListingStatus.Pending };
            db.Properties.Add(p);
        }
        input.ApplyTo(p);
        p.UpdatedAt = now;
        if (form.ContainsKey("autoDelete"))
            p.AutoDelete = FormsApi.Bool(form, "autoDelete");
        var order = p.Images.Count == 0 ? 0 : p.Images.Max(i => i.SortOrder) + 1;
        foreach (var name in saved)
            p.Images.Add(new PropertyImage { FileName = name, SortOrder = order++ });
        if (publish && p.Status != ListingStatus.Published)
            ListingRules.Approve(p, now, days ?? site.Value.DefaultPropertyDays);
        else if (days is { } n && p.Status == ListingStatus.Published)
            p.ExpiresAt = now.AddDays(n); // the admin moved the end date of a live property
        await db.SaveChangesAsync();
        await log.WriteAsync(isNew ? "property.create" : "property.edit", "Property", p.Id,
            $"{(isNew ? "إضافة" : "تعديل")} «{p.Title}»" + (publish ? " مع النشر" : ""));
        return TypedResults.Ok(new SavedId(p.Id));
    }

    private static async Task<Results<NoContent, NotFound, BadRequest>> ToggleFlag(int id, string flag, AppDbContext db, CityClock clock, AdminLog log)
    {
        if (flag is not ("verified" or "featured"))
            return TypedResults.BadRequest();
        var p = await db.Properties.FindAsync(id);
        if (p is null)
            return TypedResults.NotFound();
        if (flag == "verified") p.IsVerified = !p.IsVerified;
        else p.IsFeatured = !p.IsFeatured;
        p.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync();
        await log.WriteAsync("property.flag", "Property", id,
            flag == "verified" ? $"{(p.IsVerified ? "توثيق" : "إلغاء توثيق")} «{p.Title}»" : $"{(p.IsFeatured ? "تمييز" : "إلغاء تمييز")} «{p.Title}»");
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> DeletePropertyImage(int id, int imageId, AppDbContext db, ImageStore images)
    {
        var img = await db.PropertyImages.FirstOrDefaultAsync(i => i.Id == imageId && i.PropertyId == id);
        if (img is not null)
        {
            images.Delete(img.FileName);
            db.PropertyImages.Remove(img);
            await db.SaveChangesAsync();
        }
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> DeleteProperty(int id, Moderation moderation)
    {
        await moderation.DeletePropertyAsync(id);
        return TypedResults.NoContent();
    }
}
