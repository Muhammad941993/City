using System.Net;
using System.Text.RegularExpressions;
using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CityGuide.Tests;

/// <summary>The /search page, run against the dev in-memory database (it used to crash there on PostgreSQL's ILike).</summary>
public class SearchTests
{
    private static async Task<(WebApplicationFactory<Program> Factory, HttpClient Client)> StartAsync(int extraPlaces = 0, int extraProperties = 0, bool propertiesOn = true)
    {
        var f = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.UseSetting("Database:InMemory", "true");
            b.UseSetting("Database:InMemoryName", Guid.NewGuid().ToString());
        });

        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await scope.ServiceProvider.GetRequiredService<FeatureService>().SetAsync(Features.Properties, propertiesOn);
            var health = db.Categories.First(c => c.Slug == "health");
            var area = db.Areas.OrderBy(a => a.SortOrder).First();
            var now = DateTime.UtcNow;

            Place Make(string name, string phone, string? description = null) => new()
            {
                Name = name, Phone = phone, Description = description, CategoryId = health.Id, AreaId = area.Id,
                Status = ListingStatus.Published, CreatedAt = now, UpdatedAt = now,
            };
            db.Places.AddRange(
                Make("صيدلية النور", "01011112222", "خدمة 24 ساعة للأدوية"),
                Make("Care Pets Clinic", "01033334444"),
                Make("Abc Clinic", "01055556666"));
            db.Properties.Add(new Property
            {
                Purpose = ListingPurpose.Sale, Type = PropertyType.Apartment, Price = 900_000, Size = 120, AreaId = area.Id,
                Description = "قريبة من الحديقة", AdvertiserName = "x", AdvertiserPhone = "01000000000",
                Status = ListingStatus.Published, CreatedAt = now, UpdatedAt = now, PublishedAt = now, ExpiresAt = now.AddDays(20),
            });
            for (var i = 0; i < extraPlaces; i++)
                db.Places.Add(Make($"عيادة اختبار {i}", $"0107000{i:0000}"));
            for (var i = 0; i < extraProperties; i++)
                db.Properties.Add(new Property
                {
                    Purpose = ListingPurpose.Sale, Type = PropertyType.Apartment, Price = 1_000_000 + i, Size = 100, AreaId = area.Id,
                    AdvertiserName = "x", AdvertiserPhone = "01000000000", Status = ListingStatus.Published,
                    CreatedAt = now, UpdatedAt = now, PublishedAt = now, ExpiresAt = now.AddDays(20),
                });
            await db.SaveChangesAsync();
        }

        var c = f.CreateClient();
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 Chrome/120");
        return (f, c);
    }

    private static int Cards(string html, string kind) => Regex.Matches(html, $"class=\"card {kind}-card\"").Count;

    private static async Task<string> SearchAsync(HttpClient c, string q)
    {
        var r = await c.GetAsync("/search?q=" + Uri.EscapeDataString(q));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode); // must never be a 500
        return await r.Content.ReadAsStringAsync();
    }

    [Theory]
    [InlineData("صيدلية", 1)]        // part of the name
    [InlineData("النور", 1)]
    [InlineData("صحة", 3)]           // category name: all three places are in "health"
    [InlineData("أدوية", 1)]         // description
    [InlineData("01011112222", 1)]   // phone number
    [InlineData("وسط البلد", 6)]     // area name: our 3 places plus the 3 seeded emergency numbers in the same area
    [InlineData("care pets", 1)]     // lower-case search finds a mixed-case name
    [InlineData("CLINIC", 2)]        // upper-case search too
    [InlineData("لا يوجد شيء كده", 0)]
    public async Task Finds_places(string query, int expected)
    {
        var (f, c) = await StartAsync();
        await using var _ = f;
        Assert.Equal(expected, Cards(await SearchAsync(c, query), "place"));
    }

    [Theory]
    [InlineData("a%")]   // % must be taken literally, not as "anything"
    [InlineData("ab_")]  // _ must be taken literally, not as "any one character"
    public async Task Wildcard_characters_are_not_wildcards(string query)
    {
        var (f, c) = await StartAsync();
        await using var _ = f;
        Assert.Equal(0, Cards(await SearchAsync(c, query), "place"));
    }

    [Theory]
    [InlineData("شقة", 1)]       // property type word
    [InlineData("الحديقة", 1)]   // description
    [InlineData("وسط البلد", 1)] // area
    [InlineData("مصنع", 0)]
    public async Task Finds_properties_when_the_feature_is_on(string query, int expected)
    {
        var (f, c) = await StartAsync();
        await using var _ = f;
        Assert.Equal(expected, Cards(await SearchAsync(c, query), "prop"));
    }

    [Fact]
    public async Task Results_are_paged_15_at_a_time_in_both_groups()
    {
        // The first area ("وسط البلد") holds every place and property: 20 places (3 + 3 emergency + 14) and 35 properties.
        var (f, c) = await StartAsync(extraPlaces: 14, extraProperties: 34);
        await using var _ = f;
        const string q = "وسط البلد";

        var p1 = await SearchAsync(c, q);
        Assert.Equal((15, 15), (Cards(p1, "place"), Cards(p1, "prop")));
        Assert.Contains("من الدليل (20)", p1);
        Assert.Contains("من العقارات (35)", p1);
        Assert.Contains("1 / 3", p1);
        Assert.Contains("p=2", p1);
        Assert.Contains("q=" + Uri.EscapeDataString(q), p1); // the pager keeps the search words


        var r2 = await (await c.GetAsync($"/search?q={Uri.EscapeDataString(q)}&p=2")).Content.ReadAsStringAsync();
        Assert.Equal((5, 15), (Cards(r2, "place"), Cards(r2, "prop")));

        var r3 = await (await c.GetAsync($"/search?q={Uri.EscapeDataString(q)}&p=3")).Content.ReadAsStringAsync();
        Assert.Equal((0, 5), (Cards(r3, "place"), Cards(r3, "prop")));
        Assert.Contains("خلصت نتائج الدليل", r3); // the directory group has run out before the property group

        var far = await (await c.GetAsync($"/search?q={Uri.EscapeDataString(q)}&p=999")).Content.ReadAsStringAsync();
        Assert.Equal((0, 5), (Cards(far, "place"), Cards(far, "prop"))); // clamped to the last page
        var neg = await (await c.GetAsync($"/search?q={Uri.EscapeDataString(q)}&p=-7")).Content.ReadAsStringAsync();
        Assert.Equal((15, 15), (Cards(neg, "place"), Cards(neg, "prop"))); // clamped to the first page
    }

    [Fact]
    public async Task A_short_result_list_has_no_pager()
    {
        var (f, c) = await StartAsync();
        await using var _ = f;
        Assert.DoesNotContain("class=\"pager\"", await SearchAsync(c, "صيدلية"));
    }

    // ---- Narrowing by category ----

    private static async Task<string> GetAsync(HttpClient c, string url)
    {
        var r = await c.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return await r.Content.ReadAsStringAsync();
    }

    // "وسط البلد" is the area of everything in these tests: 3 health places, the 3 seeded emergency numbers and 1 property.
    private static readonly string Area = Uri.EscapeDataString("وسط البلد");

    [Fact]
    public async Task Chips_show_how_many_results_each_category_has()
    {
        var (f, c) = await StartAsync();
        await using var _ = f;
        var html = await GetAsync(c, $"/search?q={Area}");
        Assert.Contains("الكل (7)", html);
        Assert.Contains("صحة (3)", html);
        Assert.Contains("طوارئ (3)", html);
        Assert.Contains("عقارات (1)", html);
        Assert.DoesNotContain("حرفيون (", html); // categories without results get no chip
    }

    [Fact]
    public async Task Choosing_a_category_shows_only_its_places_and_hides_properties()
    {
        var (f, c) = await StartAsync();
        await using var _ = f;
        var html = await GetAsync(c, $"/search?q={Area}&cat=health");
        Assert.Equal(3, Cards(html, "place"));
        Assert.Equal(0, Cards(html, "prop"));
        Assert.Contains("من صحة (3)", html);
        Assert.DoesNotContain("من العقارات", html);
        Assert.DoesNotContain("إسعاف", html); // an emergency number is not shown under "health"
        Assert.Contains("الكل (7)", html);    // chips still show the whole picture
    }

    [Fact]
    public async Task Choosing_properties_shows_only_properties()
    {
        var (f, c) = await StartAsync();
        await using var _ = f;
        var html = await GetAsync(c, $"/search?q={Area}&cat={CityGuide.Web.Pages.SearchModel.PropertiesScope}");
        Assert.Equal(0, Cards(html, "place"));
        Assert.Equal(1, Cards(html, "prop"));
        Assert.DoesNotContain("من الدليل", html);
    }

    [Fact]
    public async Task An_unknown_category_means_search_everything()
    {
        var (f, c) = await StartAsync();
        await using var _ = f;
        var html = await GetAsync(c, $"/search?q={Area}&cat=does-not-exist");
        Assert.Equal((6, 1), (Cards(html, "place"), Cards(html, "prop")));
    }

    [Fact]
    public async Task Properties_scope_is_ignored_when_the_feature_is_off()
    {
        var (f, c) = await StartAsync(propertiesOn: false);
        await using var _ = f;
        var html = await GetAsync(c, $"/search?q={Area}&cat={CityGuide.Web.Pages.SearchModel.PropertiesScope}");
        Assert.Equal(6, Cards(html, "place"));
        Assert.DoesNotContain("عقارات (", html);
        Assert.DoesNotContain(">عقارات</option>", html);
    }

    [Fact]
    public async Task A_category_with_no_match_offers_to_search_everywhere()
    {
        var (f, c) = await StartAsync();
        await using var _ = f;
        var html = await GetAsync(c, "/search?q=clinic&cat=emergency"); // "clinic" exists only under health
        Assert.Equal(0, Cards(html, "place"));
        Assert.Contains("في التصنيف ده", html);
        Assert.Contains("دوّر في كل التصنيفات", html);
        Assert.Contains("صحة (2)", html); // the chip tells the visitor where the results are
    }

    [Fact]
    public async Task Paging_keeps_the_chosen_category()
    {
        var (f, c) = await StartAsync(extraPlaces: 20); // 23 health places = 2 pages
        await using var _ = f;
        var p1 = await GetAsync(c, $"/search?q={Area}&cat=health");
        Assert.Equal(15, Cards(p1, "place"));
        Assert.Contains("cat=health", System.Net.WebUtility.HtmlDecode(Regex.Match(p1, "href=\"([^\"]*p=2[^\"]*)\"").Groups[1].Value));

        var p2 = await GetAsync(c, $"/search?q={Area}&cat=health&p=2");
        Assert.Equal(8, Cards(p2, "place"));
    }

    [Fact]
    public async Task The_category_picker_lists_categories_and_remembers_the_choice()
    {
        var (f, c) = await StartAsync();
        await using var _ = f;
        var html = await GetAsync(c, "/search?cat=health"); // no words typed yet
        Assert.Contains("كل التصنيفات", html);
        Assert.Matches("<option value=\"health\"[^>]*selected", html);
        Assert.Contains(">عقارات</option>", html);
    }

    // ---- The place card ----

    [Fact]
    public async Task Each_place_card_links_to_its_page_and_has_call_and_whatsapp_buttons()
    {
        var (f, c) = await StartAsync();
        await using var _ = f;
        var html = await GetAsync(c, "/search?q=" + Uri.EscapeDataString("صيدلية"));

        Assert.Equal(1, Cards(html, "place"));
        Assert.Matches("class=\"place-head\" href=\"/places/[0-9]+\"", html); // the top of the card opens the place page
        Assert.Contains("href=\"tel:01011112222\"", html);                  // one-tap call
        Assert.Contains("https://wa.me/201011112222", html);                 // WhatsApp
        Assert.Contains("class=\"wa-text\">واتساب<", html);                  // keeps a text label (hidden visually on phones)
        Assert.DoesNotContain(">التفاصيل<", html);                          // the old, duplicate "details" button is gone
    }
}
