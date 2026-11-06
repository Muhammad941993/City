using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace CityGuide.Web.Pages.Suggestions;

/// <summary>Public poll: published suggestions to vote on, plus a form to add one (hidden until the admin publishes it).</summary>
[EnableRateLimiting(RateLimits.Suggestions)]
public class IndexModel(AppDbContext db, SuggestionService suggestions, Turnstile captcha) : PageModel
{
    public List<Suggestion> Options { get; private set; } = new();
    public HashSet<int> Voted { get; private set; } = new();
    public int TotalVotes { get; private set; }

    [BindProperty] public string? Text { get; set; }
    public string? Error { get; private set; }
    [TempData] public bool Sent { get; set; }

    public async Task OnGetAsync() => await LoadAsync();

    public async Task<IActionResult> OnPostAddAsync()
    {
        if (!await captcha.VerifyAsync(HttpContext))
            Error = "اتأكد إنك مش روبوت وجرب تاني.";
        else
            Error = await suggestions.AddAsync(Text);

        if (Error is not null)
        {
            await LoadAsync();
            return Page();
        }
        Sent = true;
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostVoteAsync(int id)
    {
        var voted = VoteCookie.Parse(Request.Cookies[VoteCookie.Name]);
        var adding = !voted.Contains(id);
        if (await suggestions.VoteAsync(id, adding))
        {
            if (adding) voted.Add(id); else voted.Remove(id);
            Response.Cookies.Append(VoteCookie.Name, VoteCookie.Serialize(voted), new CookieOptions
            {
                Expires = DateTimeOffset.UtcNow.AddYears(1),
                HttpOnly = true,
                IsEssential = true,
                SameSite = SameSiteMode.Lax,
                Secure = Request.IsHttps,
            });
        }
        return Redirect($"/suggestions#opt-{id}");
    }

    private async Task LoadAsync()
    {
        Voted = VoteCookie.Parse(Request.Cookies[VoteCookie.Name]);
        Options = await db.Suggestions.AsNoTracking().Where(s => s.IsPublic)
            .OrderByDescending(s => s.Votes).ThenByDescending(s => s.CreatedAt).Take(100).ToListAsync();
        TotalVotes = Options.Sum(o => o.Votes);
    }
}
