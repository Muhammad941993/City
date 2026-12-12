using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;

namespace CityGuide.Tests;

public class SeoTests
{
    private const string Browser = "Mozilla/5.0 (Windows NT 10.0; Win64) Chrome/120 Safari/537.36";

    // ---- unit ----------------------------------------------------------------------------

    private static IQueryCollection Q(params (string, string)[] items) =>
        new QueryCollection(items.GroupBy(i => i.Item1).ToDictionary(g => g.Key, g => new StringValues(g.Select(x => x.Item2).ToArray())));

    [Fact]
    public void Canonical_drops_tracking_parameters_and_keeps_the_rest()
    {
        Assert.Equal("https://x.test/places/5", Seo.Canonical("https://x.test", "/places/5", Q()));
        Assert.Equal("https://x.test/places/5", Seo.Canonical("https://x.test", "/places/5",
            Q(("utm_source", "wa"), ("utm_medium", "x"), ("fbclid", "abc"), ("gclid", "1"))));
        Assert.Equal("https://x.test/properties?purpose=Rent", Seo.Canonical("https://x.test", "/properties",
            Q(("purpose", "Rent"), ("utm_campaign", "z"))));
    }

    [Theory]
    [InlineData("01012345678", "+201012345678")]
    [InlineData("+20 101 234 5678", "+201012345678")]
    [InlineData("0482345678", "+20482345678")]
    [InlineData("123", "123")]
    public void International_phone(string input, string expected) => Assert.Equal(expected, Seo.InternationalPhone(input));

    private static Place SamplePlace() => new()
    {
        Id = 7, Name = "صيدلية الشفاء", Phone = "01012345678", Address = "شارع الجمهورية", Description = "صيدلية 24 ساعة",
        MapUrl = "https://maps.example/x", OpensAt = new TimeOnly(9, 0), ClosesAt = new TimeOnly(23, 30), WeeklyDayOff = DayOfWeek.Friday,
    };

    [Fact]
    public void Place_json_ld_is_valid_and_has_the_expected_fields()
    {
        var json = Seo.PlaceJsonLd(SamplePlace(), "https://x.test", "وسط البلد", "/uploads/a.webp");
        var root = JsonDocument.Parse(json).RootElement;

        Assert.Equal("https://schema.org", root.GetProperty("@context").GetString());
        Assert.Equal("LocalBusiness", root.GetProperty("@type").GetString());
        Assert.Equal("صيدلية الشفاء", root.GetProperty("name").GetString());
        Assert.Equal("+201012345678", root.GetProperty("telephone").GetString());
        Assert.Equal("https://x.test/places/7", root.GetProperty("url").GetString());
        Assert.Equal("https://x.test/uploads/a.webp", root.GetProperty("image").GetString());
        var addr = root.GetProperty("address");
        Assert.Equal("شارع الجمهورية", addr.GetProperty("streetAddress").GetString());
        Assert.Equal("وسط البلد", addr.GetProperty("addressLocality").GetString());
        Assert.Equal("EG", addr.GetProperty("addressCountry").GetString());

        var hours = root.GetProperty("openingHoursSpecification");
        Assert.Equal("09:00", hours.GetProperty("opens").GetString());
        Assert.Equal("23:30", hours.GetProperty("closes").GetString());
        var days = hours.GetProperty("dayOfWeek").EnumerateArray().Select(d => d.GetString()).ToList();
        Assert.Equal(6, days.Count);
        Assert.DoesNotContain("Friday", days);
    }

    [Fact]
    public void Place_json_ld_handles_24_hours_and_missing_data()
    {
        var p = new Place { Id = 1, Name = "x", Phone = "123", Is24Hours = true };
        var root = JsonDocument.Parse(Seo.PlaceJsonLd(p, "https://x.test", null, null)).RootElement;
        var hours = root.GetProperty("openingHoursSpecification");
        Assert.Equal("00:00", hours.GetProperty("opens").GetString());
        Assert.Equal(7, hours.GetProperty("dayOfWeek").GetArrayLength());
        Assert.False(root.TryGetProperty("image", out _));
        Assert.False(root.TryGetProperty("description", out _));
        Assert.False(root.GetProperty("address").TryGetProperty("streetAddress", out _));

        var noHours = new Place { Id = 2, Name = "y", Phone = "01012345678" };
        Assert.False(JsonDocument.Parse(Seo.PlaceJsonLd(noHours, "https://x.test", null, null)).RootElement.TryGetProperty("openingHoursSpecification", out _));
    }

    [Fact]
    public void Json_ld_can_never_close_the_script_tag()
    {
        var p = SamplePlace();
        p.Name = "</script><script>alert(1)</script>";
        p.Description = "a & b <b>\"quoted\"</b>";
        var json = Seo.PlaceJsonLd(p, "https://x.test", "<x>", null);

        Assert.DoesNotContain("</", json);
        Assert.DoesNotContain("<", json);
        Assert.Equal(p.Name, JsonDocument.Parse(json).RootElement.GetProperty("name").GetString()); // still round-trips
    }

    [Fact]
    public void Website_json_ld()
    {
        var root = JsonDocument.Parse(Seo.WebSiteJsonLd("دليل المدينة", "https://x.test")).RootElement;
        Assert.Equal("WebSite", root.GetProperty("@type").GetString());
        Assert.Equal("https://x.test/", root.GetProperty("url").GetString());
    }

    // ---- through the real app ------------------------------------------------------------

    private static WebApplicationFactory<Program> Create() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.UseSetting("Database:InMemory", "true");
            b.UseSetting("Database:InMemoryName", Guid.NewGuid().ToString());
            b.UseSetting("RateLimits:GlobalPerMinute", "1000");
            b.UseSetting("RateLimits:DirectoryPerMinute", "1000");
        });

    private static HttpClient Client(WebApplicationFactory<Program> f)
    {
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", Browser);
        return c;
    }

    private static string? Canonical(string html) => Regex.Match(html, "<link rel=\"canonical\" href=\"([^\"]*)\"").Groups[1].Value is { Length: > 0 } v ? System.Net.WebUtility.HtmlDecode(v) : null;
    private static bool HasNoIndex(string html) => Regex.IsMatch(html, "<meta name=\"robots\" content=\"noindex\"");

    [Fact]
    public async Task Sitemap_uses_full_addresses_even_without_a_configured_base_url()
    {
        await using var f = Create(); // Site:BaseUrl is "" in appsettings.json
        var xml = await Client(f).GetStringAsync("/sitemap.xml");
        var locs = Regex.Matches(xml, "<loc>([^<]*)</loc>").Select(m => m.Groups[1].Value).ToList();
        Assert.NotEmpty(locs);
        Assert.All(locs, l => Assert.StartsWith("http://localhost/", l));
    }

    [Fact]
    public async Task Place_page_has_canonical_without_tracking_and_valid_structured_data()
    {
        await using var f = Create();
        var c = Client(f);
        var id = Regex.Match(await c.GetStringAsync("/sitemap.xml"), "/places/(\\d+)").Groups[1].Value;

        var html = await c.GetStringAsync($"/places/{id}?utm_source=whatsapp&fbclid=xyz");
        Assert.Equal($"http://localhost/places/{id}", Canonical(html));
        Assert.False(HasNoIndex(html));

        Assert.Contains("<script type=\"application/ld+json\">", html); // literal "+", not an HTML entity
        var ld = Regex.Match(html, "<script type=\"application/ld\\+json\">(.*?)</script>", RegexOptions.Singleline).Groups[1].Value;
        Assert.True(ld.Length > 0, "no JSON-LD found; script tags: " + string.Join(" | ", Regex.Matches(html, "<script[^>]*>").Select(m => m.Value)));
        var root = JsonDocument.Parse(ld).RootElement;
        Assert.Equal("LocalBusiness", root.GetProperty("@type").GetString());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("name").GetString()));
        Assert.Equal("122", root.GetProperty("telephone").GetString()); // the seeded place is the police short code, which stays as-is
    }

    [Fact]
    public async Task Home_page_has_website_structured_data_canonical_and_default_share_image()
    {
        await using var f = Create();
        var html = await Client(f).GetStringAsync("/");
        Assert.Equal("http://localhost/", Canonical(html));
        Assert.Contains("\"@type\":\"WebSite\"", html);
        Assert.Contains("<meta property=\"og:image\" content=\"http://localhost/img/share.png\">", html);
        Assert.Contains("og:image:width\" content=\"1200\"", html);
        Assert.Contains("rel=\"manifest\" href=\"/site.webmanifest\"", html);
        Assert.Contains("rel=\"apple-touch-icon\"", html);
    }

    [Fact]
    public async Task Category_pages_sub_categories_stay_indexable_and_district_filters_are_noindex()
    {
        await using var f = Create();
        var c = Client(f);
        string slug; int subId; int areaId;
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var parent = await db.Categories.Include(x => x.Children).FirstAsync(x => x.ParentId == null && x.Children.Count > 0);
            slug = parent.Slug; subId = parent.Children.First().Id;
            areaId = (await db.Areas.FirstAsync()).Id;
        }

        var plain = await c.GetStringAsync($"/directory/{slug}");
        Assert.Equal($"http://localhost/directory/{slug}", Canonical(plain));
        Assert.False(HasNoIndex(plain));

        var sub = await c.GetStringAsync($"/directory/{slug}?sub={subId}&utm_source=x");
        Assert.Equal($"http://localhost/directory/{slug}?sub={subId}", Canonical(sub));
        Assert.False(HasNoIndex(sub));

        var filtered = await c.GetStringAsync($"/directory/{slug}?sub={subId}&area={areaId}");
        Assert.True(HasNoIndex(filtered));
        Assert.Null(Canonical(filtered)); // noindex pages carry no canonical (the signals would contradict)
    }

    [Fact]
    public async Task Pages_that_are_noindex_for_other_reasons_have_no_canonical()
    {
        await using var f = Create();
        var html = await Client(f).GetStringAsync("/search?q=a");
        Assert.True(HasNoIndex(html));
        Assert.Null(Canonical(html));
    }

    [Fact]
    public async Task Manifest_and_icons_are_served()
    {
        await using var f = Create();
        var c = Client(f);

        var m = await c.GetAsync("/site.webmanifest");
        Assert.Equal(HttpStatusCode.OK, m.StatusCode);
        Assert.Equal("application/manifest+json", m.Content.Headers.ContentType!.MediaType);
        var root = JsonDocument.Parse(await m.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("standalone", root.GetProperty("display").GetString());
        Assert.Equal("rtl", root.GetProperty("dir").GetString());
        Assert.Equal("ar", root.GetProperty("lang").GetString());
        Assert.StartsWith("دليل", root.GetProperty("name").GetString());

        var icons = root.GetProperty("icons").EnumerateArray().ToList();
        Assert.Contains(icons, i => i.GetProperty("sizes").GetString() == "192x192");
        Assert.Contains(icons, i => i.GetProperty("sizes").GetString() == "512x512" && i.GetProperty("purpose").GetString() == "any");
        Assert.Contains(icons, i => i.GetProperty("purpose").GetString() == "maskable");
        foreach (var i in icons)
        {
            var r = await c.GetAsync(i.GetProperty("src").GetString());
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.Equal("image/png", r.Content.Headers.ContentType!.MediaType);
        }

        foreach (var path in new[] { "/apple-touch-icon.png", "/img/share.png" })
            Assert.Equal("image/png", (await c.GetAsync(path)).Content.Headers.ContentType!.MediaType);
        Assert.Equal("image/svg+xml", (await c.GetAsync("/favicon.svg")).Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public void Generated_images_have_the_documented_sizes()
    {
        var web = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "CityGuide.Web", "wwwroot");
        (string File, int W, int H)[] expected =
        [
            ("img/icon-192.png", 192, 192), ("img/icon-512.png", 512, 512), ("img/icon-maskable-512.png", 512, 512),
            ("apple-touch-icon.png", 180, 180), ("img/share.png", 1200, 630),
        ];
        foreach (var (file, w, h) in expected)
        {
            var bytes = File.ReadAllBytes(Path.Combine(web, file));
            Assert.Equal([0x89, 0x50, 0x4E, 0x47], bytes[..4]); // PNG signature
            // PNG IHDR: width and height are big-endian ints at byte 16 and 20
            Assert.Equal(w, (bytes[16] << 24) | (bytes[17] << 16) | (bytes[18] << 8) | bytes[19]);
            Assert.Equal(h, (bytes[20] << 24) | (bytes[21] << 16) | (bytes[22] << 8) | bytes[23]);
        }
    }
}
