using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace CityGuide.Web.Services;

/// <summary>Result of one category page: the category, its districts and one page of places.</summary>
public record CategoryPage(Category Category, List<Area> Areas, List<Place> Places, int Total, int PageNumber, int Pages);

/// <summary>A search chip: a category (or properties) with its number of matches.</summary>
public record SearchChip(string Key, string Label, int Count);

/// <summary>Result of one search. <see cref="Cat"/> is the scope actually used (null = everything).</summary>
public record SearchResult(
    string? Cat, bool Searched, bool PropertiesEnabled, List<Category> TopCategories, List<SearchChip> Chips, int AllTotal,
    List<Place> Places, List<Property> Properties, int PlacesTotal, int PropertiesTotal, int PageNumber, int Pages);

/// <summary>
/// The directory's read queries (category listing and search), shared by the Razor pages and the JSON API
/// so both always show the same results.
/// </summary>
public class DirectoryQueries(AppDbContext db, CityClock clock, FeatureService features)
{
    /// <summary>Places per page on category and search pages (a small page makes bulk copying take many requests).</summary>
    public const int PageSize = 15;

    /// <summary>Search scope that means "properties only". It can never clash with a category slug (those have no underscores).</summary>
    public const string PropertiesScope = "_properties";

    /// <summary>One page of a top-level category, optionally narrowed to a sub-category and a district. Null when the slug is unknown.</summary>
    public async Task<CategoryPage?> CategoryAsync(string slug, int? sub, int? area, int page)
    {
        var category = await db.Categories.AsNoTracking()
            .Include(c => c.Children)
            .FirstOrDefaultAsync(c => c.Slug == slug && c.ParentId == null);
        if (category is null)
            return null;

        var areas = await db.AreasAsync();

        var ids = category.Children.Select(c => c.Id).Append(category.Id).ToList();
        var q = db.PublicPlaces();
        q = sub is { } s && ids.Contains(s)
            ? q.Where(p => p.CategoryId == s)
            : q.Where(p => ids.Contains(p.CategoryId));
        if (area is { } a)
            q = q.Where(p => p.AreaId == a);

        var total = await q.CountAsync();
        var pages = Math.Max(1, (total + PageSize - 1) / PageSize);
        page = Math.Clamp(page, 1, pages); // out-of-range page numbers fall back to a real page
        var places = await q.OrderByDescending(p => p.IsVerified).ThenBy(p => p.Name).ThenBy(p => p.Id)
            .Skip((page - 1) * PageSize).Take(PageSize).ToListAsync();
        return new CategoryPage(category, areas, places, total, page, pages);
    }

    /// <summary>
    /// One search box across the directory and the property listings, optionally narrowed to one category
    /// (or to properties). Page N shows the Nth <see cref="PageSize"/> results of each group.
    /// </summary>
    public async Task<SearchResult> SearchAsync(string? q, string? cat, int page)
    {
        var propertiesEnabled = features.IsEnabled(Features.Properties);
        var topCategories = await db.Categories.AsNoTracking().Where(c => c.ParentId == null).OrderBy(c => c.SortOrder).ToListAsync();

        // Ignore a category that does not exist (or properties when that feature is off): search everything instead.
        cat = cat?.Trim();
        var selected = topCategories.FirstOrDefault(c => c.Slug == cat);
        if (!(selected is not null || (cat == PropertiesScope && propertiesEnabled)))
            cat = null;

        var showPlaces = cat != PropertiesScope;
        var showProperties = propertiesEnabled && string.IsNullOrEmpty(cat) || cat == PropertiesScope;

        var terms = Queries.Terms(q);
        if (terms.Length == 0)
            return new SearchResult(cat, false, propertiesEnabled, topCategories, [], 0, [], [], 0, 0, 1, 1);

        var places = db.PublicPlaces();
        foreach (var t in terms)
        {
            // Lower-case both sides and use LIKE: works on PostgreSQL and on the in-memory database used for development.
            var like = $"%{EscapeLike(t)}%".ToLowerInvariant();
            places = places.Where(p =>
                EF.Functions.Like(p.Name.ToLower(), like, "\\") ||
                EF.Functions.Like(p.Category!.Name.ToLower(), like, "\\") ||
                (p.Category!.Parent != null && EF.Functions.Like(p.Category.Parent.Name.ToLower(), like, "\\")) ||
                EF.Functions.Like(p.Area!.Name.ToLower(), like, "\\") ||
                (p.Description != null && EF.Functions.Like(p.Description.ToLower(), like, "\\")) ||
                p.Phone.Contains(t));
        }

        // How many matches each top-level category has (before narrowing), for the chips.
        var perCategory = (await places
            .GroupBy(p => p.Category!.ParentId ?? p.CategoryId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToListAsync()).ToDictionary(x => x.Id, x => x.Count);

        IQueryable<Property>? props = null;
        var allProperties = 0;
        if (propertiesEnabled)
        {
            // Property types are enums, so map Arabic words like "شقة" to the type.
            var types = Enum.GetValues<PropertyType>().Where(pt => terms.Any(t => pt.Ar().Contains(t) || t.Contains(pt.Ar()))).ToList();
            props = PropertySearch.Apply(db.PropertiesWithDetails(), new PropertyFilter(), clock.UtcNow);
            foreach (var t in terms)
            {
                var like = $"%{EscapeLike(t)}%".ToLowerInvariant();
                var isType = types.Any(pt => pt.Ar().Contains(t) || t.Contains(pt.Ar()));
                props = props.Where(p =>
                    (isType && types.Contains(p.Type)) ||
                    EF.Functions.Like(p.Area!.Name.ToLower(), like, "\\") ||
                    (p.Description != null && EF.Functions.Like(p.Description.ToLower(), like, "\\")));
            }
            allProperties = await props.CountAsync();
        }

        var chips = topCategories
            .Where(c => perCategory.GetValueOrDefault(c.Id) > 0)
            .OrderByDescending(c => perCategory[c.Id]).ThenBy(c => c.SortOrder)
            .Select(c => new SearchChip(c.Slug, c.Name, perCategory[c.Id]))
            .ToList();
        if (allProperties > 0)
            chips.Add(new SearchChip(PropertiesScope, "عقارات", allProperties));
        var allTotal = perCategory.Values.Sum() + allProperties;

        // Narrow to the chosen category, or to properties only.
        var placesTotal = 0;
        if (selected is not null)
        {
            var ids = await db.Categories.Where(c => c.Id == selected.Id || c.ParentId == selected.Id).Select(c => c.Id).ToListAsync();
            places = places.Where(p => ids.Contains(p.CategoryId));
            placesTotal = perCategory.GetValueOrDefault(selected.Id);
        }
        else if (showPlaces)
        {
            placesTotal = perCategory.Values.Sum();
        }
        var propertiesTotal = showProperties ? allProperties : 0;

        var pages = Math.Max(1, Math.Max(PageCount(placesTotal), PageCount(propertiesTotal)));
        page = Math.Clamp(page, 1, pages); // out-of-range page numbers fall back to a real page
        var skip = (page - 1) * PageSize;

        var placeList = showPlaces
            ? await places.OrderByDescending(p => p.IsVerified).ThenBy(p => p.Name).ThenBy(p => p.Id).Skip(skip).Take(PageSize).ToListAsync()
            : [];
        var propertyList = props is not null && showProperties
            ? await props.Skip(skip).Take(PageSize).ToListAsync()
            : [];

        return new SearchResult(cat, true, propertiesEnabled, topCategories, chips, allTotal,
            placeList, propertyList, placesTotal, propertiesTotal, page, pages);
    }

    private static int PageCount(int total) => (total + PageSize - 1) / PageSize;

    private static string EscapeLike(string s) => s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
