using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace CityGuide.Web.Services;

/// <summary>Voted option ids kept in a cookie (no login, so "one vote per device").</summary>
public static class VoteCookie
{
    public const string Name = "cg.votes";
    private const int MaxIds = 200;

    public static HashSet<int> Parse(string? value)
    {
        var ids = new HashSet<int>();
        if (string.IsNullOrEmpty(value) || value.Length > 2000)
            return ids;
        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(part, out var id) && id > 0 && ids.Count < MaxIds)
                ids.Add(id);
        return ids;
    }

    public static string Serialize(IEnumerable<int> ids) => string.Join(',', ids.Take(MaxIds));
}

/// <summary>Poll logic for the "what should we build next" suggestions, used by the public page and the admin page.</summary>
public class SuggestionService(AppDbContext db)
{
    /// <summary>Saves a new, hidden suggestion. Returns an error message, or null when saved.</summary>
    public async Task<string?> AddAsync(string? text)
    {
        text = TextClean.Block(text);
        if (string.IsNullOrEmpty(text) || text.Length < Suggestion.MinLength)
            return $"اكتب الاقتراح (على الأقل {Suggestion.MinLength} حروف).";
        if (text.Length > Suggestion.MaxLength)
            return $"الاقتراح طويل (الحد الأقصى {Suggestion.MaxLength} حرف).";

        db.Suggestions.Add(new Suggestion { Text = text, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Adds (+1) or removes (-1) one vote on a published option. False when the option is missing or not public.</summary>
    public async Task<bool> VoteAsync(int id, bool add)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var s = await db.Suggestions.FirstOrDefaultAsync(x => x.Id == id && x.IsPublic);
            if (s is null)
                return false;
            s.Votes = Math.Max(0, s.Votes + (add ? 1 : -1));
            try
            {
                await db.SaveChangesAsync();
                return true;
            }
            catch (DbUpdateConcurrencyException)
            {
                db.ChangeTracker.Clear(); // someone voted at the same moment; reload and try again
            }
        }
        return false;
    }

    public async Task<int> SetPublicAsync(IReadOnlyCollection<int> ids, bool isPublic)
    {
        var rows = await db.Suggestions.Where(s => ids.Contains(s.Id) && s.IsPublic != isPublic).ToListAsync();
        foreach (var s in rows) s.IsPublic = isPublic;
        await db.SaveChangesAsync();
        return rows.Count;
    }

    public async Task<int> DeleteAsync(IReadOnlyCollection<int> ids)
    {
        var rows = await db.Suggestions.Where(s => ids.Contains(s.Id)).ToListAsync();
        db.Suggestions.RemoveRange(rows);
        await db.SaveChangesAsync();
        return rows.Count;
    }

    /// <summary>Deletes hidden (never published) suggestions created before <paramref name="cutoff"/>.</summary>
    public async Task<int> DeleteOldHiddenAsync(DateTime cutoff)
    {
        var rows = await db.Suggestions.Where(s => !s.IsPublic && s.CreatedAt < cutoff).ToListAsync();
        db.Suggestions.RemoveRange(rows);
        await db.SaveChangesAsync();
        return rows.Count;
    }
}
