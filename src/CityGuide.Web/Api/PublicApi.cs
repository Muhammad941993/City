using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CityGuide.Web.Api;

/// <summary>
/// Read-only JSON API for the separate frontend (decision 026), under <c>/api/v1</c>. Every endpoint reuses the same
/// queries and rules as the Razor pages, keeps the same rate limits, and answers 404 for a switched-off feature.
/// Only the frontend may call it (see <see cref="FrontendGate"/>).
/// </summary>
public static class PublicApi
{
    public const string Prefix = "/api/v1";

    public static void MapPublicApi(this WebApplication app)
    {
        // Program.cs keeps the HTML error and "not found" pages away from /api, so empty 404s stay empty.
        var api = app.MapGroup(Prefix).WithTags("Public");

        api.MapGet("/site", Site);
        api.MapGet("/areas", Areas);
        api.MapGet("/home", Home);
        api.MapGet("/directory", Directory).RequireRateLimiting(RateLimits.Directory);
        api.MapGet("/directory/{slug}", Category).RequireRateLimiting(RateLimits.Directory);
        api.MapGet("/places/{id:int}", Place);
        api.MapGet("/search", Search).RequireRateLimiting(RateLimits.Search);
        api.MapGet("/properties", Properties);
        api.MapGet("/properties/{id:int}", Property);
        api.MapForms();
        api.MapAdmin();
        api.MapGet("/suggestions", Suggestions);
        api.MapPost("/suggestions", AddSuggestion).RequireRateLimiting(RateLimits.Suggestions);
        api.MapPost("/suggestions/{id:int}/vote", VoteSuggestion).RequireRateLimiting(RateLimits.Suggestions);
    }

    /// <summary>Site name, contact number and which features are switched on (the frontend's layout and menu use these).</summary>
    private static SiteInfo Site(IOptions<SiteOptions> site, FeatureService features, Turnstile captcha)
    {
        var s = site.Value;
        var wa = string.IsNullOrEmpty(s.WhatsApp) ? null : s.WhatsApp;
        return new SiteInfo(s.SiteName, s.CityName, wa, Phone.WhatsAppLink(wa), string.IsNullOrEmpty(s.BaseUrl) ? null : s.BaseUrl.TrimEnd('/'),
            new FeatureFlags(features.IsEnabled(Features.Properties), features.IsEnabled(Features.Images), features.IsEnabled(Features.Suggestions)),
            captcha.Options.Enabled ? captcha.Options.SiteKey : null);
    }

    private static Task<List<AreaItem>> Areas(AppDbContext db, PublicCache cache) =>
        cache.GetAsync("areas", async () => (await db.AreasAsync()).Select(ApiMapper.Area).ToList());

    /// <summary>Home page: categories, emergency numbers and (when properties are on) the 6 latest listings, offers and wanted together like the properties list.</summary>
    private static Task<HomePage> Home(AppDbContext db, CityClock clock, FeatureService features, ApiMapper map, PublicCache cache) =>
        // The switches are part of the key: turning a feature on or off changes the answer.
        cache.GetAsync($"home:{features.IsEnabled(Features.Properties)}:{features.IsEnabled(Features.Images)}", () => LoadHomeAsync(db, clock, features, map));

    private static async Task<HomePage> LoadHomeAsync(AppDbContext db, CityClock clock, FeatureService features, ApiMapper map)
    {
        var categories = await db.TopCategoriesAsync();
        var latest = features.IsEnabled(Features.Properties)
            ? await PropertySearch.Apply(db.PropertiesWithDetails(), new PropertyFilter { Kind = null }, clock.UtcNow).Take(6).ToListAsync()
            : [];
        var emergency = await db.EmergencyAsync();
        return new HomePage(
            categories.Select(c => ApiMapper.Category(c)).ToList(),
            emergency.Select(map.PlaceCard).ToList(),
            latest.Select(map.PropertyCard).ToList());
    }

    /// <summary>All top-level categories with their sub-categories and number of published places.</summary>
    private static Task<List<CategoryItem>> Directory(AppDbContext db, PublicCache cache) =>
        cache.GetAsync("directory", () => LoadDirectoryAsync(db));

    private static async Task<List<CategoryItem>> LoadDirectoryAsync(AppDbContext db)
    {
        var categories = await db.Categories.AsNoTracking()
            .Where(c => c.ParentId == null).Include(c => c.Children).OrderBy(c => c.SortOrder).ToListAsync();
        var counts = (await db.PublicPlaces()
            .GroupBy(p => p.Category!.ParentId ?? p.CategoryId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync()).ToDictionary(x => x.Key, x => x.Count);
        return categories.Select(c => ApiMapper.Category(c, counts.GetValueOrDefault(c.Id), children: true)).ToList();
    }

    /// <summary>One category: <c>?sub=</c> sub-category id, <c>?area=</c> district id, <c>?p=</c> page (15 places per page).</summary>
    private static async Task<Results<Ok<CategoryPageResult>, NotFound>> Category(
        string slug, int? sub, int? area, int? p, DirectoryQueries directory, ApiMapper map)
    {
        var r = await directory.CategoryAsync(slug, sub, area, p ?? 1);
        if (r is null)
            return TypedResults.NotFound();
        return TypedResults.Ok(new CategoryPageResult(
            ApiMapper.Category(r.Category, r.Total, children: true),
            r.Areas.Select(ApiMapper.Area).ToList(), sub, area,
            new Paged<PlaceCard>(r.Places.Select(map.PlaceCard).ToList(), r.Total, r.PageNumber, r.Pages, DirectoryQueries.PageSize)));
    }

    private static async Task<Results<Ok<PlaceDetail>, NotFound>> Place(
        int id, AppDbContext db, ApiMapper map, IOptions<SiteOptions> site, HttpRequest request)
    {
        var place = await db.PublicPlaces().FirstOrDefaultAsync(x => x.Id == id);
        return place is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(map.PlaceDetail(place, Seo.BaseUrl(site.Value, request)));
    }

    /// <summary>Search: <c>?q=</c> words, <c>?cat=</c> category slug or <c>_properties</c>, <c>?p=</c> page.</summary>
    private static async Task<SearchPageResult> Search(string? q, string? cat, int? p, DirectoryQueries directory, ApiMapper map)
    {
        var r = await directory.SearchAsync(q, cat, p ?? 1);
        return new SearchPageResult(
            q ?? "", r.Cat, r.Searched, r.TopCategories.Select(c => ApiMapper.Category(c)).ToList(), r.Chips, r.AllTotal,
            r.Places.Select(map.PlaceCard).ToList(), r.PlacesTotal,
            r.Properties.Select(map.PropertyCard).ToList(), r.PropertiesTotal,
            r.PageNumber, r.Pages, DirectoryQueries.PageSize);
    }

    /// <summary>Property listings with the same filters as /properties (20 per page; purpose defaults to sale).</summary>
    private static async Task<Results<Ok<Paged<PropertyCard>>, NotFound>> Properties(
        ListingPurpose? purpose, ListingKind? kind, PropertyType? type, int? area, decimal? minPrice, decimal? maxPrice, int? minSize, int? maxSize,
        AdvertiserType? advertiser, PropertySort? sort, int? p,
        AppDbContext db, CityClock clock, FeatureService features, ApiMapper map)
    {
        if (!features.IsEnabled(Features.Properties))
            return TypedResults.NotFound();

        const int pageSize = 20; // same as the Razor list
        var filter = new PropertyFilter
        {
            Kind = kind, // no kind = offers and wanted together
            Purpose = purpose ?? ListingPurpose.Sale,
            Type = type,
            AreaId = area,
            MinPrice = minPrice,
            MaxPrice = maxPrice,
            MinSize = minSize,
            MaxSize = maxSize,
            Advertiser = advertiser,
            Sort = sort ?? PropertySort.Newest,
        };
        var q = PropertySearch.Apply(db.PropertiesWithDetails(), filter, clock.UtcNow);
        var total = await q.CountAsync();
        var pages = Math.Max(1, (total + pageSize - 1) / pageSize);
        var page = Math.Clamp(p ?? 1, 1, pages);
        var items = await q.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return TypedResults.Ok(new Paged<PropertyCard>(items.Select(map.PropertyCard).ToList(), total, page, pages, pageSize));
    }

    private static async Task<Results<Ok<PropertyDetail>, NotFound>> Property(
        int id, AppDbContext db, CityClock clock, FeatureService features, ApiMapper map)
    {
        if (!features.IsEnabled(Features.Properties))
            return TypedResults.NotFound();

        var now = clock.UtcNow;
        var property = await db.PropertiesWithDetails().WherePubliclyVisible(now).FirstOrDefaultAsync(x => x.Id == id);
        if (property is null)
            return TypedResults.NotFound();
        var similar = await PropertySearch.Similar(db.PropertiesWithDetails(), property, now).Take(3).ToListAsync();
        return TypedResults.Ok(map.PropertyDetail(property, similar));
    }

    /// <summary>Published suggestions, most votes first. <c>Voted</c> comes from the visitor's vote cookie, if the frontend forwards it.</summary>
    private static async Task<Results<Ok<SuggestionsPage>, NotFound>> Suggestions(
        AppDbContext db, FeatureService features, HttpRequest request)
    {
        if (!features.IsEnabled(Features.Suggestions))
            return TypedResults.NotFound();

        var voted = VoteCookie.Parse(request.Cookies[VoteCookie.Name]);
        var options = await db.Suggestions.AsNoTracking().Where(s => s.IsPublic)
            .OrderByDescending(s => s.Votes).ThenByDescending(s => s.CreatedAt).Take(100).ToListAsync();
        return TypedResults.Ok(new SuggestionsPage(
            options.Select(s => new SuggestionItem(s.Id, s.Text, s.Votes, voted.Contains(s.Id))).ToList(),
            options.Sum(s => s.Votes)));
    }

    /// <summary>New suggestion (hidden until the admin publishes it). 400 with a message for the visitor when it is refused.</summary>
    private static async Task<Results<NoContent, BadRequest<ApiError>, NotFound>> AddSuggestion(
        NewSuggestion body, HttpContext ctx, SuggestionService suggestions, Turnstile captcha, FeatureService features)
    {
        if (!features.IsEnabled(Features.Suggestions))
            return TypedResults.NotFound();
        if (!await captcha.VerifyTokenAsync(body.TurnstileToken, ctx.Connection.RemoteIpAddress))
            return TypedResults.BadRequest(new ApiError("اتأكد إنك مش روبوت وجرب تاني."));
        var error = await suggestions.AddAsync(body.Text);
        return error is null ? TypedResults.NoContent() : TypedResults.BadRequest(new ApiError(error));
    }

    /// <summary>Toggles this visitor's vote (the vote cookie is forwarded by the frontend and returned updated).</summary>
    private static async Task<Results<Ok<VoteResult>, NotFound>> VoteSuggestion(
        int id, HttpContext ctx, SuggestionService suggestions, FeatureService features)
    {
        var request = ctx.Request;
        if (!features.IsEnabled(Features.Suggestions))
            return TypedResults.NotFound();
        var voted = VoteCookie.Parse(request.Cookies[VoteCookie.Name]);
        var adding = !voted.Contains(id);
        if (!await suggestions.VoteAsync(id, adding))
            return TypedResults.NotFound();
        if (adding) voted.Add(id); else voted.Remove(id);
        var serialized = VoteCookie.Serialize(voted);
        // The browser calls the API directly, so the API stores the vote cookie itself (still returned in the body too).
        ctx.Response.Cookies.Append(VoteCookie.Name, serialized, CrossSiteCookies.Options(
            ctx.RequestServices.GetRequiredService<IConfiguration>(), ctx.RequestServices.GetRequiredService<IHostEnvironment>(),
            DateTimeOffset.UtcNow.AddYears(1)));
        return TypedResults.Ok(new VoteResult(adding, serialized));
    }
}
