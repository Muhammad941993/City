using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace CityGuide.Web.Pages.Admin;

/// <summary>Read-only history of what admins did, newest first.</summary>
public class LogModel(AppDbContext db) : PageModel
{
    public const int PageSize = 50;

    // "page" is reserved by Razor Pages, so the page number travels as ?p=.
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNumber { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public string? Action { get; set; }

    public List<AdminLogEntry> Items { get; private set; } = new();
    public int Total { get; private set; }
    public int Pages => Math.Max(1, (Total + PageSize - 1) / PageSize);

    public async Task OnGetAsync()
    {
        var q = db.AdminLog.AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(Action)) q = q.Where(l => l.Action == Action);

        Total = await q.CountAsync();
        PageNumber = Math.Clamp(PageNumber, 1, Pages);
        Items = await q.OrderByDescending(l => l.At).ThenByDescending(l => l.Id)
            .Skip((PageNumber - 1) * PageSize).Take(PageSize).ToListAsync();
    }
}
