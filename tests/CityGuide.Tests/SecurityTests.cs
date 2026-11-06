using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CityGuide.Tests;

/// <summary>Runs the real app in memory (dev in-memory database) and checks rate limits, bot filter, headers and paging.</summary>
public class SecurityTests
{
    private const string Browser = "Mozilla/5.0 (Windows NT 10.0; Win64) Chrome/120 Safari/537.36";

    private static WebApplicationFactory<Program> Create(params (string Key, string Value)[] settings) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.UseSetting("Database:InMemory", "true");
            b.UseSetting("Database:InMemoryName", Guid.NewGuid().ToString());
            foreach (var (k, v) in settings) b.UseSetting(k, v);
        });

    private static HttpClient Client(WebApplicationFactory<Program> f, string? userAgent = Browser)
    {
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        c.DefaultRequestHeaders.UserAgent.Clear();
        if (userAgent is not null) c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", userAgent);
        return c;
    }

    [Fact]
    public async Task Pages_carry_security_headers()
    {
        await using var f = Create();
        var r = await Client(f).GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("default-src 'self'", r.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Contains("frame-ancestors 'none'", r.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("nosniff", r.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("strict-origin-when-cross-origin", r.Headers.GetValues("Referrer-Policy").Single());
        Assert.True(r.Headers.Contains("Permissions-Policy"));
    }

    [Fact]
    public async Task Admin_pages_are_never_cached_or_indexed()
    {
        await using var f = Create();
        var r = await Client(f).GetAsync("/admin/login");
        Assert.Contains("no-store", r.Headers.CacheControl!.ToString());
        Assert.Contains("noindex", r.Headers.GetValues("X-Robots-Tag").Single());

        var anon = await Client(f).GetAsync("/admin"); // not logged in
        Assert.Equal(HttpStatusCode.Redirect, anon.StatusCode);
        Assert.Contains("/admin/login", anon.Headers.Location!.ToString());
    }

    [Theory]
    [InlineData("python-requests/2.31", HttpStatusCode.Forbidden)]
    [InlineData("Scrapy/2.11 (+https://scrapy.org)", HttpStatusCode.Forbidden)]
    [InlineData("curl/8.4.0", HttpStatusCode.Forbidden)]
    [InlineData(null, HttpStatusCode.Forbidden)] // no User-Agent at all
    [InlineData("Mozilla/5.0 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)", HttpStatusCode.OK)]
    [InlineData("WhatsApp/2.23.20", HttpStatusCode.OK)]
    [InlineData(Browser, HttpStatusCode.OK)]
    public async Task Bot_filter(string? userAgent, HttpStatusCode expected)
    {
        await using var f = Create();
        var r = await Client(f, userAgent).GetAsync("/");
        Assert.Equal(expected, r.StatusCode);
    }

    [Fact]
    public async Task Crawler_files_are_open_to_every_client()
    {
        await using var f = Create();
        var c = Client(f, "python-requests/2.31");
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/robots.txt")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/sitemap.xml")).StatusCode);
    }

    [Fact]
    public async Task Directory_listing_is_rate_limited_and_tells_the_client_when_to_retry()
    {
        await using var f = Create(("RateLimits:DirectoryPerMinute", "3"));
        var c = Client(f);
        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/directory")).StatusCode);

        var blocked = await c.GetAsync("/directory");
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.True(blocked.Headers.Contains("Retry-After"));
        Assert.Contains("طلبات كتير", await blocked.Content.ReadAsStringAsync());

        // Other pages are not affected by the directory bucket.
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/policy")).StatusCode);
    }

    [Fact]
    public async Task Admin_login_attempts_are_limited_but_the_page_can_still_be_opened()
    {
        await using var f = Create(("RateLimits:LoginPer10Minutes", "2"));
        var c = Client(f);
        var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["email"] = "a@b.c", ["password"] = "x" });

        // No anti-forgery token, so each attempt is refused (400) but still counts.
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync("/admin/login", form)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync("/admin/login", form)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await c.PostAsync("/admin/login", form)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/admin/login")).StatusCode);
    }

    [Fact]
    public async Task Global_limit_counts_pages_but_not_static_files()
    {
        await using var f = Create(("RateLimits:GlobalPerMinute", "5"));
        var c = Client(f);
        for (var i = 0; i < 20; i++)
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/css/site.css")).StatusCode);

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/policy")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await c.GetAsync("/policy")).StatusCode);
    }

    [Fact]
    public async Task Category_pages_show_15_places_at_a_time()
    {
        await using var f = Create();
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var cat = db.Categories.First(c => c.Slug == "health");
            var area = db.Areas.First();
            for (var i = 0; i < 35; i++)
                db.Places.Add(new Place
                {
                    Name = $"مكان {i:00}", Phone = $"0100000{i:0000}", CategoryId = cat.Id, AreaId = area.Id,
                    Status = ListingStatus.Published, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
                });
            db.SaveChanges();
        }

        var c = Client(f);
        static int Cards(string html) => Regex.Matches(html, "class=\"card place-card\"").Count;

        var p1 = await c.GetStringAsync("/directory/health");
        Assert.Equal(15, Cards(p1));
        Assert.Contains("1 / 3", p1);
        Assert.Contains("p=2", p1);

        Assert.Equal(15, Cards(await c.GetStringAsync("/directory/health?p=2")));
        Assert.Equal(5, Cards(await c.GetStringAsync("/directory/health?p=3")));
        Assert.Equal(5, Cards(await c.GetStringAsync("/directory/health?p=999"))); // clamped to the last page
        Assert.Equal(15, Cards(await c.GetStringAsync("/directory/health?p=-4"))); // clamped to the first page
    }

    [Fact]
    public async Task Property_list_pages_by_20_with_working_next_links()
    {
        await using var f = Create();
        using (var scope = f.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<FeatureService>().SetAsync(Features.Properties, true);
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var area = db.Areas.First();
            var now = DateTime.UtcNow;
            for (var i = 0; i < 25; i++)
                db.Properties.Add(new Property
                {
                    Purpose = ListingPurpose.Sale, Type = PropertyType.Apartment, Price = 1_000_000 + i, Size = 100, AreaId = area.Id,
                    AdvertiserName = "x", AdvertiserPhone = "01000000000", Status = ListingStatus.Published,
                    CreatedAt = now, UpdatedAt = now, PublishedAt = now, ExpiresAt = now.AddDays(20),
                });
            db.SaveChanges();
        }

        var c = Client(f);
        static int Cards(string html) => Regex.Matches(html, "class=\"card prop-card\"").Count;
        var p1 = await c.GetStringAsync("/properties");
        Assert.Equal(20, Cards(p1));
        Assert.Contains("p=2", p1);
        Assert.Equal(5, Cards(await c.GetStringAsync("/properties?p=2")));
    }

    // ---- Unit tests ----

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("python-requests/2.0", true)]
    [InlineData("Go-http-client/1.1", true)]
    [InlineData("Mozilla/5.0 HeadlessChrome/120", true)]
    [InlineData("Mozilla/5.0 (Linux; Android 14) Chrome/120 Mobile Safari/537.36", false)]
    [InlineData("Mozilla/5.0 (iPhone) AppleWebKit Version/17 Safari/604.1", false)]
    [InlineData("Googlebot/2.1", false)]
    public void Bot_filter_rules(string? ua, bool blocked) => Assert.Equal(blocked, BotFilterMiddleware.IsBlocked(ua));

    [Theory]
    [InlineData("ChangeMe-2026", false, true)]
    [InlineData("short1!", false, true)]
    [InlineData("CHANGE_ME_Long-Password1", false, true)]
    [InlineData("a-Long-Real-Passphrase-9", false, false)]
    [InlineData("", false, false)] // nothing configured: no admin is created from config
    [InlineData("ChangeMe-2026", true, false)] // development may use the dev password
    public void Production_refuses_weak_admin_passwords(string password, bool development, bool problem) =>
        Assert.Equal(problem, StartupChecks.AdminPasswordProblem(password, development) is not null);

    // ---- Guards that keep the Content-Security-Policy from silently breaking ----

    private static string WebProjectDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CityGuide.sln"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "src", "CityGuide.Web");
    }

    [Fact]
    public void Pages_have_no_inline_event_handlers_or_unapproved_inline_scripts()
    {
        var views = Directory.GetFiles(Path.Combine(WebProjectDir(), "Pages"), "*.cshtml", SearchOption.AllDirectories);
        var handler = new Regex(@"\son(click|change|submit|input|load|keyup|keydown|focus|blur)\s*=", RegexOptions.IgnoreCase);
        var inlineScript = new Regex(@"<script(?![^>]*\bsrc=)[^>]*>(.*?)</script>", RegexOptions.Singleline | RegexOptions.IgnoreCase);

        foreach (var file in views)
        {
            var text = File.ReadAllText(file);
            Assert.False(handler.IsMatch(text), $"{file} has an inline event handler (use a data-* attribute handled in site.js).");
            foreach (Match m in inlineScript.Matches(text))
            {
                // Structured data (JSON-LD) is data, not executable script: the browser never runs it.
                if (Regex.IsMatch(m.Value, @"^<script\s+type\s*=\s*\\?""application/ld\+json\\?""\s*>", RegexOptions.IgnoreCase)) continue;
                Assert.True(Hash(m.Groups[1].Value) == SecurityHeadersMiddleware.InlineScriptHash,
                    $"{file} has an inline script that the Content-Security-Policy does not allow.");
            }
        }
    }

    [Fact]
    public void Layout_inline_script_matches_the_csp_hash()
    {
        var layout = File.ReadAllText(Path.Combine(WebProjectDir(), "Pages", "Shared", "_Layout.cshtml"));
        var script = Regex.Match(layout, @"<script>(document\.documentElement\.classList\.add\('js'\))</script>").Groups[1].Value;
        Assert.Equal(SecurityHeadersMiddleware.InlineScriptHash, Hash(script));
    }

    private static string Hash(string script) =>
        $"'sha256-{Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(script)))}'";
}
