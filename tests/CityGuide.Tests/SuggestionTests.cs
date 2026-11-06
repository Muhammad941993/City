using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace CityGuide.Tests;

public class SuggestionTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly SuggestionService _svc;

    public SuggestionTests()
    {
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _svc = new SuggestionService(_db);
    }

    public void Dispose() => _db.Dispose();

    private async Task<int> AddAsync(string text = "اضافة قسم المطاعم", bool isPublic = false, int votes = 0, DateTime? created = null)
    {
        var s = new Suggestion { Text = text, IsPublic = isPublic, Votes = votes, CreatedAt = created ?? DateTime.UtcNow };
        _db.Suggestions.Add(s);
        await _db.SaveChangesAsync();
        return s.Id;
    }

    [Fact]
    public async Task New_suggestion_is_hidden_by_default()
    {
        Assert.Null(await _svc.AddAsync("  اضافة قسم المطاعم  "));
        var s = await _db.Suggestions.SingleAsync();
        Assert.False(s.IsPublic);
        Assert.Equal(0, s.Votes);
        Assert.Equal("اضافة قسم المطاعم", s.Text);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abcd")]
    public async Task Too_short_or_empty_is_rejected(string? text)
    {
        Assert.NotNull(await _svc.AddAsync(text));
        Assert.Empty(_db.Suggestions);
    }

    [Fact]
    public async Task Too_long_is_rejected()
    {
        Assert.NotNull(await _svc.AddAsync(new string('x', Suggestion.MaxLength + 1)));
        Assert.Null(await _svc.AddAsync(new string('x', Suggestion.MaxLength)));
    }

    [Fact]
    public async Task Votes_only_count_on_public_suggestions()
    {
        var hidden = await AddAsync();
        var pub = await AddAsync(isPublic: true);

        Assert.False(await _svc.VoteAsync(hidden, true));
        Assert.False(await _svc.VoteAsync(9999, true));
        Assert.True(await _svc.VoteAsync(pub, true));

        Assert.Equal(0, (await _db.Suggestions.FindAsync(hidden))!.Votes);
        Assert.Equal(1, (await _db.Suggestions.AsNoTracking().FirstAsync(s => s.Id == pub)).Votes);
    }

    [Fact]
    public async Task Removing_a_vote_never_goes_below_zero()
    {
        var pub = await AddAsync(isPublic: true, votes: 1);
        await _svc.VoteAsync(pub, false);
        await _svc.VoteAsync(pub, false);
        Assert.Equal(0, (await _db.Suggestions.AsNoTracking().FirstAsync(s => s.Id == pub)).Votes);
    }

    [Fact]
    public async Task Publish_hide_and_delete()
    {
        var a = await AddAsync();
        var b = await AddAsync();
        var c = await AddAsync();

        Assert.Equal(2, await _svc.SetPublicAsync([a, b], true));
        Assert.Equal(2, await _db.Suggestions.CountAsync(s => s.IsPublic));
        Assert.Equal(0, await _svc.SetPublicAsync([a], true)); // already public

        Assert.Equal(1, await _svc.SetPublicAsync([a], false));
        Assert.Equal(2, await _svc.DeleteAsync([a, c, 12345]));
        Assert.Equal([b], await _db.Suggestions.Select(s => s.Id).ToListAsync());
    }

    [Fact]
    public async Task Purge_deletes_only_old_hidden_suggestions()
    {
        var now = DateTime.UtcNow;
        var oldHidden = await AddAsync(created: now.AddDays(-40));
        var newHidden = await AddAsync(created: now.AddDays(-2));
        var oldPublic = await AddAsync(isPublic: true, created: now.AddDays(-40));

        Assert.Equal(1, await _svc.DeleteOldHiddenAsync(now.AddDays(-30)));
        var left = await _db.Suggestions.Select(s => s.Id).ToListAsync();
        Assert.DoesNotContain(oldHidden, left);
        Assert.Contains(newHidden, left);
        Assert.Contains(oldPublic, left);
    }

    [Fact]
    public void Vote_cookie_ignores_junk_and_roundtrips()
    {
        Assert.Equal(new HashSet<int> { 1, 5, 9 }, VoteCookie.Parse("1,5,x,-3,0,9,,5"));
        Assert.Empty(VoteCookie.Parse(null));
        Assert.Empty(VoteCookie.Parse(new string('1', 2500)));
        Assert.Equal("1,2", VoteCookie.Serialize([1, 2]));
        Assert.Equal(200, VoteCookie.Parse(string.Join(',', Enumerable.Range(1, 500))).Count);
    }
}
