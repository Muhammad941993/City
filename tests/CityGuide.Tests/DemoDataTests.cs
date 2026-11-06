using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace CityGuide.Tests;

public class DemoDataTests
{
    private static async Task<AppDbContext> NewDbAsync()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await Seeder.SeedTaxonomyAsync(db);
        return db;
    }

    [Fact]
    public async Task Adds_four_sections_with_sixty_published_places_each_and_only_once()
    {
        using var db = await NewDbAsync();
        var before = await db.Categories.CountAsync(c => c.ParentId == null);

        await DemoData.SeedAsync(db);
        await DemoData.SeedAsync(db); // second run must not duplicate anything

        Assert.Equal(before + 4, await db.Categories.CountAsync(c => c.ParentId == null));
        foreach (var slug in new[] { "pets", "cars", "fitness", "finance" })
        {
            var ids = await db.Categories.Where(c => c.Slug == slug || c.Parent!.Slug == slug).Select(c => c.Id).ToListAsync();
            Assert.Equal(DemoData.PlacesPerSection, await db.Places.CountAsync(p => ids.Contains(p.CategoryId) && p.Status == ListingStatus.Published));
        }
        Assert.Equal(await db.Places.CountAsync(), await db.Places.Select(p => p.Phone).Distinct().CountAsync()); // every phone is unique

        // Every demo sub-section holds exactly one page (15 places), so choosing one is never crowded.
        var perSub = await db.Places.Where(p => p.Category!.Parent!.Slug == "pets").GroupBy(p => p.CategoryId).Select(g => g.Count()).ToListAsync();
        Assert.Equal(new[] { 15, 15, 15, 15 }, perSub);
    }
}
