using System.ComponentModel.DataAnnotations;
using System.Globalization;
using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CityGuide.Web.Api;

/// <summary>A refused form: a general message and/or one message per field (field names are the camelCase form names).</summary>
public record FormError(string? Error, Dictionary<string, string> Fields);

/// <summary>Body of the report endpoints. <see cref="Removal"/> = "remove my number" (the message is then optional).</summary>
public record ReportBody(string? Message, bool Removal, string? TurnstileToken);

/// <summary>A place's current data, to pre-fill the "suggest a correction" form. Times are "HH:mm"; the day off is a .NET day name.</summary>
public record PlaceFormData(
    string Name, int CategoryId, int AreaId, string Phone, string? WhatsApp, string? Address, string? MapUrl, string? Description,
    bool Is24Hours, string? OpensAt, string? ClosesAt, string? WeeklyDayOff);

/// <summary>Everything the add-place form needs to draw its pickers.</summary>
public record PlaceFormOptions(List<CategoryItem> Categories, List<AreaItem> Areas, bool ImagesEnabled, int MaxImages, int MaxImageMegabytes);

/// <summary>Everything the add-property form needs to draw its pickers.</summary>
public record PropertyFormOptions(List<AreaItem> Areas, int MaxImages, int DefaultDays, int MaxImageMegabytes);

/// <summary>
/// The public forms as JSON/multipart endpoints (decision 034): reports, add place (or a correction), add property.
/// They run the same rules as the Razor forms (<see cref="PlaceInput"/>, <see cref="PropertyInput"/>, the spam check, the
/// image checks) and answer 204 on success or 400 with <see cref="FormError"/>. Forms with photos arrive as multipart.
/// </summary>
public static class FormsApi
{
    public static void MapForms(this RouteGroupBuilder api)
    {
        api.MapGet("/places/{id:int}/form", PlaceForm);
        api.MapGet("/forms/place", PlaceOptions);
        api.MapGet("/forms/property", PropertyOptions);
        api.MapPost("/places/{id:int}/report", ReportPlace).RequireRateLimiting(RateLimits.Submit);
        api.MapPost("/properties/{id:int}/report", ReportProperty).RequireRateLimiting(RateLimits.Submit);
        api.MapPost("/places", AddPlace).DisableAntiforgery().RequireRateLimiting(RateLimits.Submit);
        api.MapPost("/properties", AddProperty).DisableAntiforgery().RequireRateLimiting(RateLimits.Submit);
    }

    private const string RobotMessage = "اتأكد إنك مش روبوت وجرب تاني.";

    private static BadRequest<FormError> Refuse(string error) => TypedResults.BadRequest(new FormError(error, []));

    // ---------- reports ----------

    private static async Task<Results<NoContent, BadRequest<FormError>, NotFound>> ReportPlace(
        int id, ReportBody body, HttpContext ctx, AppDbContext db, Turnstile captcha)
    {
        if (!await db.PublicPlaces().AnyAsync(p => p.Id == id))
            return TypedResults.NotFound();
        var text = TextClean.Block(body.Message);
        if (text.Length == 0 && !body.Removal)
            return Refuse("اكتب إيه الغلط.");
        if (!await captcha.VerifyTokenAsync(body.TurnstileToken, ctx.Connection.RemoteIpAddress))
            return Refuse(RobotMessage);

        if (body.Removal)
            text = Report.RemovalPrefix + (text.Length == 0 ? "صاحب الرقم بيطلب حذفه" : text);
        db.Reports.Add(new Report { PlaceId = id, Message = text[..Math.Min(Report.MessageMax, text.Length)], CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, BadRequest<FormError>, NotFound>> ReportProperty(
        int id, ReportBody body, HttpContext ctx, AppDbContext db, CityClock clock, Turnstile captcha, FeatureService features)
    {
        if (!features.IsEnabled(Features.Properties) || !await db.Properties.WherePubliclyVisible(clock.UtcNow).AnyAsync(p => p.Id == id))
            return TypedResults.NotFound();
        var text = TextClean.Block(body.Message);
        if (text.Length == 0)
            return Refuse("اكتب إيه المشكلة.");
        if (!await captcha.VerifyTokenAsync(body.TurnstileToken, ctx.Connection.RemoteIpAddress))
            return Refuse(RobotMessage);

        db.Reports.Add(new Report { PropertyId = id, Message = text[..Math.Min(500, text.Length)], CreatedAt = clock.UtcNow });
        await db.SaveChangesAsync();
        return TypedResults.NoContent();
    }

    // ---------- data for the forms ----------

    private static async Task<Results<Ok<PlaceFormData>, NotFound>> PlaceForm(int id, AppDbContext db)
    {
        var p = await db.PublicPlaces().FirstOrDefaultAsync(x => x.Id == id);
        if (p is null)
            return TypedResults.NotFound();
        return TypedResults.Ok(new PlaceFormData(
            p.Name, p.CategoryId, p.AreaId, p.Phone, p.WhatsApp, p.Address, p.MapUrl, p.Description, p.Is24Hours,
            p.OpensAt?.ToString("HH:mm", CultureInfo.InvariantCulture), p.ClosesAt?.ToString("HH:mm", CultureInfo.InvariantCulture),
            p.WeeklyDayOff?.ToString()));
    }

    private static async Task<PlaceFormOptions> PlaceOptions(AppDbContext db, FeatureService features, IOptions<ImageOptions> images)
    {
        var all = await db.Categories.AsNoTracking().ToListAsync();
        var top = all.Where(c => c.ParentId == null).OrderBy(c => c.SortOrder)
            .Select(c => ApiMapper.Category(c, null, false) with
            {
                Children = all.Where(s => s.ParentId == c.Id).OrderBy(s => s.SortOrder)
                    .Select(s => new SubCategoryItem(s.Id, s.Name, s.Slug)).ToList(),
            }).ToList();
        return new PlaceFormOptions(top, (await db.AreasAsync()).Select(ApiMapper.Area).ToList(),
            features.IsEnabled(Features.Images), Uploads.MaxPlaceImages, Megabytes(images.Value));
    }

    /// <summary>The photo size limit in whole megabytes (rounded up), so the form can refuse a too-big photo before it is uploaded.</summary>
    private static int Megabytes(ImageOptions o) => (int)Math.Ceiling(o.MaxBytes / (1024.0 * 1024.0));

    private static async Task<Results<Ok<PropertyFormOptions>, NotFound>> PropertyOptions(AppDbContext db, FeatureService features, IOptions<SiteOptions> site, IOptions<ImageOptions> images)
    {
        if (!features.IsEnabled(Features.Properties))
            return TypedResults.NotFound();
        return TypedResults.Ok(new PropertyFormOptions((await db.AreasAsync()).Select(ApiMapper.Area).ToList(), site.Value.MaxPropertyPhotos, site.Value.DefaultPropertyDays, Megabytes(images.Value)));
    }

    // ---------- add place / property ----------

    private static async Task<Results<NoContent, BadRequest<FormError>, NotFound>> AddPlace(
        HttpContext ctx, AppDbContext db, ImageStore images, Turnstile captcha, FeatureService features)
    {
        LimitBody(ctx, 60);
        var form = await ReadFormAsync(ctx);
        if (form is null)
            return Refuse("البيانات مش مفهومة.");

        int? editOf = Int(form, "editOf");
        if (editOf is { } eid && !await db.PublicPlaces().AnyAsync(p => p.Id == eid))
            return TypedResults.NotFound();

        var input = ReadPlace(form);
        var errors = Validate(input);
        if (input.CategoryId is { } c && !await db.Categories.AnyAsync(x => x.Id == c))
            errors["categoryId"] = "اختار التصنيف";
        if (input.AreaId is { } a && !await db.Areas.AnyAsync(x => x.Id == a))
            errors["areaId"] = "اختار المنطقة";
        if (errors.Count > 0)
            return TypedResults.BadRequest(new FormError(null, errors));
        if (!await captcha.VerifyTokenAsync(Text(form, "cf-turnstile-response"), ctx.Connection.RemoteIpAddress))
            return Refuse(RobotMessage);

        var files = features.IsEnabled(Features.Images) ? form.Files : null;
        var (saved, imageError) = await SaveImagesAsync(images, files, Uploads.MaxPlaceImages);
        if (imageError is not null)
            return TypedResults.BadRequest(new FormError(null, new() { ["images"] = imageError }));

        var now = DateTime.UtcNow;
        var place = new Place { Status = ListingStatus.Pending, EditOfPlaceId = editOf, CreatedAt = now, UpdatedAt = now };
        input.ApplyTo(place);
        for (var i = 0; i < saved.Count; i++)
            place.Images.Add(new PlaceImage { FileName = saved[i], SortOrder = i });
        db.Places.Add(place);
        await db.SaveChangesAsync();
        return TypedResults.NoContent();
    }

    private static async Task<Results<NoContent, BadRequest<FormError>, NotFound>> AddProperty(
        HttpContext ctx, AppDbContext db, ImageStore images, Turnstile captcha, FeatureService features, IOptions<SiteOptions> site)
    {
        if (!features.IsEnabled(Features.Properties))
            return TypedResults.NotFound();
        LimitBody(ctx, 100);
        var form = await ReadFormAsync(ctx);
        if (form is null)
            return Refuse("البيانات مش مفهومة.");

        var input = ReadProperty(form);
        var errors = Validate(input);
        if (input.AreaId is { } a && !await db.Areas.AnyAsync(x => x.Id == a))
            errors["areaId"] = "اختار المنطقة";
        // Photos are optional for every listing (offers and wanted): the form only needs type, price, size, area and contact.
        if (errors.Count > 0)
            return TypedResults.BadRequest(new FormError(null, errors));
        if (!await captcha.VerifyTokenAsync(Text(form, "cf-turnstile-response"), ctx.Connection.RemoteIpAddress))
            return Refuse(RobotMessage);

        var (saved, imageError) = await SaveImagesAsync(images, form.Files, site.Value.MaxPropertyPhotos);
        if (imageError is not null)
            return TypedResults.BadRequest(new FormError(null, new() { ["images"] = imageError }));

        var now = DateTime.UtcNow;
        var property = new Property { Status = ListingStatus.Pending, CreatedAt = now, UpdatedAt = now };
        input.ApplyTo(property);
        for (var i = 0; i < saved.Count; i++)
            property.Images.Add(new PropertyImage { FileName = saved[i], SortOrder = i });
        db.Properties.Add(property);
        await db.SaveChangesAsync();
        return TypedResults.NoContent();
    }

    // ---------- helpers ----------

    /// <summary>The PlaceInput fields of a submitted form (camelCase names), unvalidated.</summary>
    internal static PlaceInput ReadPlace(IFormCollection form)
    {
        return new PlaceInput
        {
            Name = Text(form, "name") ?? "",
            CategoryId = Int(form, "categoryId"),
            AreaId = Int(form, "areaId"),
            Phone = Text(form, "phone") ?? "",
            WhatsApp = Text(form, "whatsApp"),
            Address = Text(form, "address"),
            MapUrl = Text(form, "mapUrl"),
            Description = Block(form, "description"),
            Is24Hours = Bool(form, "is24Hours"),
            OpensAt = Time(form, "opensAt"),
            ClosesAt = Time(form, "closesAt"),
            WeeklyDayOff = Enum.TryParse<DayOfWeek>(Text(form, "weeklyDayOff"), out var day) && Enum.IsDefined(day) ? day : null,
            SubmitterName = Text(form, "submitterName"),
            SubmitterPhone = Text(form, "submitterPhone"),
        };
    }

    /// <summary>The PropertyInput fields of a submitted form (camelCase names), unvalidated.</summary>
    internal static PropertyInput ReadProperty(IFormCollection form)
    {
        return new PropertyInput
        {
            Kind = Enum.TryParse<ListingKind>(Text(form, "kind"), out var kind) && Enum.IsDefined(kind) ? kind : null,
            Purpose = Enum.TryParse<ListingPurpose>(Text(form, "purpose"), out var purpose) && Enum.IsDefined(purpose) ? purpose : null,
            Type = Enum.TryParse<PropertyType>(Text(form, "type"), out var type) && Enum.IsDefined(type) ? type : null,
            Price = Decimal(form, "price"),
            Size = Int(form, "size"),
            AreaId = Int(form, "areaId"),
            Rooms = Int(form, "rooms"),
            Bathrooms = Int(form, "bathrooms"),
            Floor = Int(form, "floor"),
            Finishing = Enum.TryParse<FinishingType>(Text(form, "finishing"), out var fin) && Enum.IsDefined(fin) ? fin : null,
            Description = Block(form, "description"),
            MapUrl = Text(form, "mapUrl"),
            AdvertiserName = Text(form, "advertiserName") ?? "",
            AdvertiserPhone = Text(form, "advertiserPhone") ?? "",
            AdvertiserType = Enum.TryParse<AdvertiserType>(Text(form, "advertiserType"), out var adv) && Enum.IsDefined(adv) ? adv : null,
        };
    }

    /// <summary>Allows photo uploads of up to <paramref name="megabytes"/> MB in this request (the Razor pages set the same limits).</summary>
    internal static void LimitBody(HttpContext ctx, int megabytes)
    {
        var feature = ctx.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false })
            feature.MaxRequestBodySize = megabytes * 1024L * 1024L;
    }

    internal static async Task<IFormCollection?> ReadFormAsync(HttpContext ctx)
    {
        if (!ctx.Request.HasFormContentType)
            return null;
        try { return await ctx.Request.ReadFormAsync(); }
        catch (Exception e) when (e is InvalidDataException or BadHttpRequestException or IOException) { return null; }
    }

    /// <summary>One line of text (name, address, phone, enum names): cleaned of control characters, line breaks turned into spaces, null when empty.</summary>
    internal static string? Text(IFormCollection f, string key) => f.TryGetValue(key, out var v) && TextClean.Line(v.ToString()) is { Length: > 0 } s ? s : null;

    /// <summary>A longer text (description): cleaned of control characters but line breaks are kept.</summary>
    internal static string? Block(IFormCollection f, string key) => f.TryGetValue(key, out var v) && TextClean.Block(v.ToString()) is { Length: > 0 } s ? s : null;
    internal static int? Int(IFormCollection f, string key) => int.TryParse(Text(f, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;
    internal static decimal? Decimal(IFormCollection f, string key) => decimal.TryParse(Text(f, key), NumberStyles.Number, CultureInfo.InvariantCulture, out var n) ? n : null;
    internal static bool Bool(IFormCollection f, string key) => Text(f, key) is "true" or "on" or "1";
    internal static TimeOnly? Time(IFormCollection f, string key) => TimeOnly.TryParse(Text(f, key), CultureInfo.InvariantCulture, out var t) ? t : null;

    /// <summary>Runs the data-annotation and custom rules of an input class; keys are the camelCase property names.</summary>
    internal static Dictionary<string, string> Validate(object input)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(input, new ValidationContext(input), results, validateAllProperties: true);
        var errors = new Dictionary<string, string>();
        foreach (var r in results)
        {
            var message = r.ErrorMessage ?? "قيمة غير صحيحة";
            foreach (var member in r.MemberNames.DefaultIfEmpty(""))
            {
                var key = member.Length == 0 ? "_" : char.ToLowerInvariant(member[0]) + member[1..];
                errors.TryAdd(key, message);
            }
        }
        return errors;
    }

    internal static async Task<(List<string> Saved, string? Error)> SaveImagesAsync(ImageStore store, IEnumerable<IFormFile>? files, int max)
    {
        var saved = new List<string>();
        var list = (files ?? []).Where(f => f.Length > 0).ToList();
        if (list.Count > max)
            return (saved, $"أقصى عدد {max} صور.");
        foreach (var f in list)
        {
            var (name, error) = await store.SaveAsync(f);
            if (name is null)
            {
                foreach (var n in saved) store.Delete(n);
                return ([], $"{f.FileName}: {error}");
            }
            saved.Add(name);
        }
        return (saved, null);
    }
}
