using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CityGuide.Web.Pages;

/// <summary>
/// One search box across the directory and the property listings. The visitor can narrow it to one category
/// (or to properties) with the picker or the chips under the box; chips show how many results each one has.
/// Results are paged: page N shows the Nth 15 results of each group. The query itself lives in
/// <see cref="DirectoryQueries.SearchAsync"/>, shared with the JSON API.
/// </summary>
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimits.Search)]
public class SearchModel(DirectoryQueries directory) : PageModel
{
    public const int PageSize = DirectoryQueries.PageSize;

    /// <summary>Value of <see cref="Cat"/> that means "properties only".</summary>
    public const string PropertiesScope = DirectoryQueries.PropertiesScope;

    [BindProperty(SupportsGet = true)] public string? Q { get; set; }

    /// <summary>Category slug, <see cref="PropertiesScope"/>, or empty for everything.</summary>
    [BindProperty(SupportsGet = true)] public string? Cat { get; set; }

    // "page" is reserved by Razor Pages (it holds the page path), so the page number travels as ?p=.
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNumber { get; set; } = 1;

    public bool Searched { get; private set; }
    public bool PropertiesEnabled { get; private set; }
    public List<Category> TopCategories { get; private set; } = new();
    public List<SearchChip> Chips { get; private set; } = new();
    public int AllTotal { get; private set; }

    public bool ShowPlaces => Cat != PropertiesScope;
    public bool ShowProperties => PropertiesEnabled && string.IsNullOrEmpty(Cat) || Cat == PropertiesScope;

    public List<Place> Places { get; private set; } = new();
    public List<Property> Properties { get; private set; } = new();
    public int PlacesTotal { get; private set; }
    public int PropertiesTotal { get; private set; }
    public int Pages { get; private set; } = 1;

    /// <summary>Link to this search with another category (empty = everything) and page.</summary>
    public string Link(string? cat, int page = 1) =>
        $"/search?q={Uri.EscapeDataString(Q ?? "")}" +
        (string.IsNullOrEmpty(cat) ? "" : $"&cat={Uri.EscapeDataString(cat)}") +
        (page > 1 ? $"&p={page}" : "");

    public async Task OnGetAsync()
    {
        var r = await directory.SearchAsync(Q, Cat, PageNumber);
        Cat = r.Cat;
        Searched = r.Searched;
        PropertiesEnabled = r.PropertiesEnabled;
        TopCategories = r.TopCategories;
        Chips = r.Chips;
        AllTotal = r.AllTotal;
        Places = r.Places;
        Properties = r.Properties;
        PlacesTotal = r.PlacesTotal;
        PropertiesTotal = r.PropertiesTotal;
        Pages = r.Pages;
        if (r.Searched)
            PageNumber = r.PageNumber;
    }
}
