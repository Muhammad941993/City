using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CityGuide.Web.Pages.Directory;

/// <summary>One category's places. The query lives in <see cref="DirectoryQueries.CategoryAsync"/>, shared with the JSON API.</summary>
[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimits.Directory)]
public class CategoryModel(DirectoryQueries directory) : PageModel
{
    [BindProperty(SupportsGet = true)] public int? Sub { get; set; }
    [BindProperty(SupportsGet = true)] public int? Area { get; set; }
    // "page" is reserved by Razor Pages (it holds the page path), so the page number travels as ?p=.
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNumber { get; set; } = 1;

    /// <summary>Places per page (a small page makes bulk copying of the list take many requests).</summary>
    public const int PageSize = DirectoryQueries.PageSize;

    public Category? Category { get; private set; }
    public List<Area> Areas { get; private set; } = new();
    public List<Place> Places { get; private set; } = new();
    public int Total { get; private set; }
    public int Pages { get; private set; } = 1;

    public async Task<IActionResult> OnGetAsync(string slug)
    {
        var r = await directory.CategoryAsync(slug, Sub, Area, PageNumber);
        if (r is null)
            return NotFound();

        (Category, Areas, Places, Total, PageNumber, Pages) = (r.Category, r.Areas, r.Places, r.Total, r.PageNumber, r.Pages);
        return Page();
    }
}
