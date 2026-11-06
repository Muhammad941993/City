using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace CityGuide.Web.Pages.Directory;

[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimits.Directory)]
public class CategoryModel(AppDbContext db) : PageModel
{
    [BindProperty(SupportsGet = true)] public int? Sub { get; set; }
    [BindProperty(SupportsGet = true)] public int? Area { get; set; }
    // "page" is reserved by Razor Pages (it holds the page path), so the page number travels as ?p=.
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNumber { get; set; } = 1;

    /// <summary>Places per page (a small page makes bulk copying of the list take many requests).</summary>
    public const int PageSize = 15;

    public Category? Category { get; private set; }
    public List<Area> Areas { get; private set; } = new();
    public List<Place> Places { get; private set; } = new();
    public int Total { get; private set; }
    public int Pages => Math.Max(1, (Total + PageSize - 1) / PageSize);

    public async Task<IActionResult> OnGetAsync(string slug)
    {
        Category = await db.Categories.AsNoTracking()
            .Include(c => c.Children)
            .FirstOrDefaultAsync(c => c.Slug == slug && c.ParentId == null);
        if (Category is null)
            return NotFound();

        Areas = await db.AreasAsync();

        var ids = Category.Children.Select(c => c.Id).Append(Category.Id).ToList();
        var q = db.PublicPlaces();
        q = Sub is { } sub && ids.Contains(sub)
            ? q.Where(p => p.CategoryId == sub)
            : q.Where(p => ids.Contains(p.CategoryId));
        if (Area is { } area)
            q = q.Where(p => p.AreaId == area);

        Total = await q.CountAsync();
        PageNumber = Math.Clamp(PageNumber, 1, Pages); // out-of-range page numbers fall back to a real page
        Places = await q.OrderByDescending(p => p.IsVerified).ThenBy(p => p.Name).ThenBy(p => p.Id)
            .Skip((PageNumber - 1) * PageSize).Take(PageSize).ToListAsync();
        return Page();
    }
}
