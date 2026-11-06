using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace CityGuide.Web.Pages;

/// <summary>
/// One search box across the directory and the property listings. The visitor can narrow it to one category
/// (or to properties) with the picker or the chips under the box; chips show how many results each one has.
/// Results are paged: page N shows the Nth 15 results of each group.
/// </summary>
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimits.Search)]
public class SearchModel(AppDbContext db, CityClock clock, FeatureService features) : PageModel
{
    public const int PageSize = 15;

    /// <summary>Value of <see cref="Cat"/> that means "properties only". It can never clash with a category slug (those have no underscores).</summary>
    public const string PropertiesScope = "_properties";

    public record Chip(string Key, string Label, int Count);

    [BindProperty(SupportsGet = true)] public string? Q { get; set; }

    /// <summary>Category slug, <see cref="PropertiesScope"/>, or empty for everything.</summary>
    [BindProperty(SupportsGet = true)] public string? Cat { get; set; }

    // "page" is reserved by Razor Pages (it holds the page path), so the page number travels as ?p=.
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNumber { get; set; } = 1;

    public bool Searched { get; private set; }
    public bool PropertiesEnabled { get; private set; }
    public List<Category> TopCategories { get; private set; } = new();
    public List<Chip> Chips { get; private set; } = new();
    public int AllTotal { get; private set; }

    public bool ShowPlaces => Cat != PropertiesScope;
    public bool ShowProperties => PropertiesEnabled && string.IsNullOrEmpty(Cat) || Cat == PropertiesScope;

    public List<Place> Places { get; private set; } = new();
    public List<Property> Properties { get; private set; } = new();
    public int PlacesTotal { get; private set; }
    public int PropertiesTotal { get; private set; }

    /// <summary>Number of pages needed by the larger of the two groups.</summary>
    public int Pages => Math.Max(1, Math.Max(PageCount(PlacesTotal), PageCount(PropertiesTotal)));

    private static int PageCount(int total) => (total + PageSize - 1) / PageSize;

    /// <summary>Link to this search with another category (empty = everything) and page.</summary>
    public string Link(string? cat, int page = 1) =>
        $"/search?q={Uri.EscapeDataString(Q ?? "")}" +
        (string.IsNullOrEmpty(cat) ? "" : $"&cat={Uri.EscapeDataString(cat)}") +
        (page > 1 ? $"&p={page}" : "");

    public async Task OnGetAsync()
    {
        PropertiesEnabled = features.IsEnabled(Features.Properties);
        TopCategories = await db.Categories.AsNoTracking().Where(c => c.ParentId == null).OrderBy(c => c.SortOrder).ToListAsync();

        // Ignore a category that does not exist (or properties when that feature is off): search everything instead.
        Cat = Cat?.Trim();
        var selected = TopCategories.FirstOrDefault(c => c.Slug == Cat);
        if (!(selected is not null || (Cat == PropertiesScope && PropertiesEnabled)))
            Cat = null;

        var terms = Queries.Terms(Q);
        if (terms.Length == 0)
            return;
        Searched = true;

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
        if (PropertiesEnabled)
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

        Chips = TopCategories
            .Where(c => perCategory.GetValueOrDefault(c.Id) > 0)
            .OrderByDescending(c => perCategory[c.Id]).ThenBy(c => c.SortOrder)
            .Select(c => new Chip(c.Slug, c.Name, perCategory[c.Id]))
            .ToList();
        if (allProperties > 0)
            Chips.Add(new Chip(PropertiesScope, "عقارات", allProperties));
        AllTotal = perCategory.Values.Sum() + allProperties;

        // Narrow to the chosen category, or to properties only.
        if (selected is not null)
        {
            var ids = await db.Categories.Where(c => c.Id == selected.Id || c.ParentId == selected.Id).Select(c => c.Id).ToListAsync();
            places = places.Where(p => ids.Contains(p.CategoryId));
            PlacesTotal = perCategory.GetValueOrDefault(selected.Id);
        }
        else if (ShowPlaces)
        {
            PlacesTotal = perCategory.Values.Sum();
        }
        PropertiesTotal = ShowProperties ? allProperties : 0;

        PageNumber = Math.Clamp(PageNumber, 1, Pages); // out-of-range page numbers fall back to a real page
        var skip = (PageNumber - 1) * PageSize;

        if (ShowPlaces)
            Places = await places.OrderByDescending(p => p.IsVerified).ThenBy(p => p.Name).ThenBy(p => p.Id)
                .Skip(skip).Take(PageSize).ToListAsync();
        if (props is not null && ShowProperties)
            Properties = await props.Skip(skip).Take(PageSize).ToListAsync();
    }

    private static string EscapeLike(string s) => s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
