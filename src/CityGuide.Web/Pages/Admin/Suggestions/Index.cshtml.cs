using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace CityGuide.Web.Pages.Admin.Suggestions;

/// <summary>Moderate visitor suggestions: publish them to the public poll, hide them again, or delete them (one by one or in bulk).</summary>
public class IndexModel(AppDbContext db, SuggestionService suggestions, CityClock clock) : PageModel
{
    public const int PageSize = 50;

    // Filters live in the query string so every action returns to the same view.
    [BindProperty(SupportsGet = true)] public string Tab { get; set; } = "new";
    [BindProperty(SupportsGet = true)] public string Sort { get; set; } = "new";
    [BindProperty(SupportsGet = true)] public int P { get; set; } = 1;

    public List<Suggestion> Items { get; private set; } = new();
    public int NewCount { get; private set; }
    public int PublicCount { get; private set; }
    public int Pages { get; private set; } = 1;

    [TempData] public string? Flash { get; set; }

    public async Task OnGetAsync()
    {
        Tab = Tab is "public" or "all" ? Tab : "new";
        Sort = Sort == "votes" ? "votes" : "new";

        NewCount = await db.Suggestions.CountAsync(s => !s.IsPublic);
        PublicCount = await db.Suggestions.CountAsync(s => s.IsPublic);

        var q = db.Suggestions.AsNoTracking().AsQueryable();
        if (Tab == "new") q = q.Where(s => !s.IsPublic);
        else if (Tab == "public") q = q.Where(s => s.IsPublic);

        var total = Tab == "new" ? NewCount : Tab == "public" ? PublicCount : NewCount + PublicCount;
        Pages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        P = Math.Clamp(P, 1, Pages);

        q = Sort == "votes"
            ? q.OrderByDescending(s => s.Votes).ThenByDescending(s => s.CreatedAt)
            : q.OrderByDescending(s => s.CreatedAt);
        Items = await q.Skip((P - 1) * PageSize).Take(PageSize).ToListAsync();
    }

    public Task<IActionResult> OnPostPublishAsync(int id) => Act(async () =>
        await suggestions.SetPublicAsync([id], true) > 0 ? "تم نشر الاقتراح للزوار." : null);

    public Task<IActionResult> OnPostHideAsync(int id) => Act(async () =>
        await suggestions.SetPublicAsync([id], false) > 0 ? "تم إخفاء الاقتراح." : null);

    public Task<IActionResult> OnPostDeleteAsync(int id) => Act(async () =>
        await suggestions.DeleteAsync([id]) > 0 ? "تم حذف الاقتراح." : null);

    /// <summary>Bulk action on the ticked rows (action = publish | hide | delete).</summary>
    public Task<IActionResult> OnPostBulkAsync(int[]? ids, string action) => Act(async () =>
    {
        if (ids is not { Length: > 0 }) return "⚠ اختار اقتراحات الأول.";
        return action switch
        {
            "publish" => $"تم نشر {await suggestions.SetPublicAsync(ids, true)} اقتراح.",
            "hide" => $"تم إخفاء {await suggestions.SetPublicAsync(ids, false)} اقتراح.",
            "delete" => $"تم حذف {await suggestions.DeleteAsync(ids)} اقتراح.",
            _ => null,
        };
    });

    /// <summary>Clean-up: delete hidden suggestions that have been waiting for more than 30 days.</summary>
    public Task<IActionResult> OnPostPurgeOldAsync() => Act(async () =>
        $"تم حذف {await suggestions.DeleteOldHiddenAsync(clock.UtcNow.AddDays(-30))} اقتراح قديم.");

    private async Task<IActionResult> Act(Func<Task<string?>> action)
    {
        Flash = await action();
        return RedirectToPage(new { Tab, Sort, P });
    }
}
