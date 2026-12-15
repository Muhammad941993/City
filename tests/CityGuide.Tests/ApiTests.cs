using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CityGuide.Web.Api;
using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CityGuide.Tests;

/// <summary>The JSON API for the separate frontend (decision 026): the key check, the real visitor IP, and the endpoints.</summary>
public class ApiTests
{
    private const string Secret = "test-secret-0123456789abcdef0123456789";

    private static WebApplicationFactory<Program> Create(params (string Key, string Value)[] settings) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.UseSetting("Database:InMemory", "true");
            b.UseSetting("Database:InMemoryName", Guid.NewGuid().ToString());
            foreach (var (k, v) in settings) b.UseSetting(k, v);
        });

    private static HttpClient Client(WebApplicationFactory<Program> f, string? key = null, string? visitorIp = null)
    {
        var c = f.CreateClient();
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 Chrome/120");
        if (key is not null) c.DefaultRequestHeaders.Add(FrontendGate.KeyHeader, key);
        if (visitorIp is not null) c.DefaultRequestHeaders.Add(FrontendGate.VisitorIpHeader, visitorIp);
        return c;
    }

    private static async Task<JsonElement> JsonAsync(HttpClient c, string url)
    {
        var r = await c.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("application/json", r.Content.Headers.ContentType?.MediaType);
        return JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;
    }

    /// <summary>Adds published places to "health" (plus one pending place) and returns the first published one.</summary>
    private static async Task<(Place Published, Place Pending)> SeedPlacesAsync(WebApplicationFactory<Program> f, int count)
    {
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var health = db.Categories.First(c => c.Slug == "health");
        var area = db.Areas.OrderBy(a => a.SortOrder).First();
        var now = DateTime.UtcNow;
        Place Make(string name, string phone, ListingStatus status) => new()
        {
            Name = name, Phone = phone, CategoryId = health.Id, AreaId = area.Id, Status = status,
            SubmitterName = "Secret Submitter", SubmitterPhone = "01099998888", CreatedAt = now, UpdatedAt = now,
        };
        var places = Enumerable.Range(0, count).Select(i => Make($"صيدلية رقم {i:00}", $"0101111{i:0000}", ListingStatus.Published)).ToList();
        var pending = Make("صيدلية لسه بتتراجع", "01022223333", ListingStatus.Pending);
        db.Places.AddRange(places);
        db.Places.Add(pending);
        await db.SaveChangesAsync();
        return (places[0], pending);
    }

    // ---------- The key check ----------

    [Fact]
    public async Task Development_without_a_configured_key_the_api_is_open()
    {
        await using var f = Create();
        var site = await JsonAsync(Client(f), "/api/v1/site");
        Assert.StartsWith("دليل", site.GetProperty("siteName").GetString());
        Assert.True(site.GetProperty("features").GetProperty("suggestions").GetBoolean());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-key")]
    [InlineData(Secret + "x")]
    public async Task With_a_configured_key_calls_without_it_are_refused(string? key)
    {
        await using var f = Create(("Frontend:Secret", Secret));
        var r = await Client(f, key).GetAsync("/api/v1/site");
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        Assert.Equal("application/json", r.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task With_the_right_key_the_api_answers_and_the_html_site_is_unaffected()
    {
        await using var f = Create(("Frontend:Secret", Secret));
        await JsonAsync(Client(f, Secret), "/api/v1/home");
        Assert.Equal(HttpStatusCode.OK, (await Client(f).GetAsync("/")).StatusCode); // pages never need the key
    }

    private static async Task<(int Status, string? Ip)> RunGateAsync(string environment, string? secret, string path, string? key, string? visitorIp)
    {
        var env = new FakeEnv { EnvironmentName = environment };
        string? seenIp = null;
        var gate = new FrontendGate(ctx => { seenIp = ctx.Connection.RemoteIpAddress?.ToString(); return Task.CompletedTask; },
            Options.Create(new FrontendOptions { Secret = secret }), env, NullLogger<FrontendGate>.Instance);
        var ctx = new DefaultHttpContext();
        ctx.Request.Path = path;
        ctx.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.1"); // what nginx/Cloudflare reported
        ctx.Response.Body = new MemoryStream();
        if (key is not null) ctx.Request.Headers[FrontendGate.KeyHeader] = key;
        if (visitorIp is not null) ctx.Request.Headers[FrontendGate.VisitorIpHeader] = visitorIp;
        await gate.InvokeAsync(ctx);
        return (ctx.Response.StatusCode, seenIp);
    }

    [Fact]
    public async Task Production_without_a_configured_key_has_no_api()
    {
        var (status, _) = await RunGateAsync("Production", null, "/api/v1/site", null, null);
        Assert.Equal(404, status);
        var (pageStatus, _) = await RunGateAsync("Production", null, "/directory", null, null);
        Assert.Equal(200, pageStatus);
    }

    [Fact]
    public async Task Visitor_ip_is_used_only_with_the_right_key()
    {
        Assert.Equal("198.51.100.7", (await RunGateAsync("Production", Secret, "/api/v1/site", Secret, "198.51.100.7")).Ip);
        Assert.Equal("2001:db8::5", (await RunGateAsync("Production", Secret, "/api/v1/site", Secret, "2001:db8::5")).Ip);

        // Forged header without the key: ignored on pages, refused on the API.
        Assert.Equal("203.0.113.1", (await RunGateAsync("Production", Secret, "/directory", null, "198.51.100.7")).Ip);
        Assert.Equal(403, (await RunGateAsync("Production", Secret, "/api/v1/site", "nope", "198.51.100.7")).Status);

        // Garbage in the IP header: keep the address we already had.
        Assert.Equal("203.0.113.1", (await RunGateAsync("Production", Secret, "/api/v1/site", Secret, "not-an-ip")).Ip);
    }

    [Fact]
    public async Task Rate_limits_count_each_visitor_separately_behind_the_frontend()
    {
        await using var f = Create(("Frontend:Secret", Secret), ("RateLimits:SearchPerMinute", "2"));
        var a = Client(f, Secret, "198.51.100.1");
        var b = Client(f, Secret, "198.51.100.2");

        await JsonAsync(a, "/api/v1/search?q=test");
        await JsonAsync(a, "/api/v1/search?q=test");
        var limited = await a.GetAsync("/api/v1/search?q=test");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("application/json", limited.Content.Headers.ContentType?.MediaType);

        await JsonAsync(b, "/api/v1/search?q=test"); // another visitor through the same Worker is not blocked
    }

    [Fact]
    public async Task Overall_limit_also_counts_each_visitor_separately_behind_the_frontend()
    {
        await using var f = Create(("Frontend:Secret", Secret), ("RateLimits:GlobalPerMinute", "3"));
        var a = Client(f, Secret, "198.51.100.1");
        var b = Client(f, Secret, "2001:db8::9");

        for (var i = 0; i < 3; i++) await JsonAsync(a, "/api/v1/home");
        var limited = await a.GetAsync("/api/v1/site");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("application/json", limited.Content.Headers.ContentType?.MediaType);
        Assert.True(limited.Headers.Contains("Retry-After"));

        for (var i = 0; i < 3; i++) await JsonAsync(b, "/api/v1/home");
    }

    [Fact]
    public async Task A_forged_visitor_ip_cannot_get_a_fresh_bucket()
    {
        // Rotating X-Visitor-IP without the key must not escape the limit: the API refuses the call outright.
        await using var f = Create(("Frontend:Secret", Secret), ("RateLimits:GlobalPerMinute", "2"));
        for (var i = 0; i < 5; i++)
        {
            var r = await Client(f, null, $"198.51.100.{i + 10}").GetAsync("/api/v1/home");
            Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        }
    }

    // ---------- SmarterASP.NET: no nginx in front (decision 041) ----------

    [Fact]
    public async Task Api_only_host_serves_the_worker_addresses_and_hides_the_old_pages()
    {
        await using var f = Create(("Frontend:Secret", Secret), ("Frontend:ApiOnly", "true"));
        var worker = Client(f, Secret, "198.51.100.1");
        var visitor = Client(f);

        var api = await worker.GetAsync("/api/v1/site");
        Assert.Equal(HttpStatusCode.OK, api.StatusCode);
        Assert.Contains("noindex", api.Headers.GetValues("X-Robots-Tag").Single());

        foreach (var path in new[] { "/healthz", "/robots.txt", "/sitemap.xml", "/site.webmanifest" })
            Assert.Equal(HttpStatusCode.OK, (await visitor.GetAsync(path)).StatusCode);

        foreach (var path in new[] { "/", "/directory", "/places/add", "/admin/login", "/css/site.css", "/Error" })
        {
            var r = await visitor.GetAsync(path);
            Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
            Assert.Contains("noindex", r.Headers.GetValues("X-Robots-Tag").Single());
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await visitor.GetAsync("/api/v1/site")).StatusCode); // still needs the key
    }

    [Fact]
    public async Task Without_api_only_the_old_pages_still_work()
    {
        await using var f = Create(("Frontend:Secret", Secret));
        Assert.Equal(HttpStatusCode.OK, (await Client(f).GetAsync("/directory")).StatusCode);
    }

    [Theory]
    [InlineData("/api/v1/site", true)]
    [InlineData("/uploads/a.webp", true)]
    [InlineData("/healthz", true)]
    [InlineData("/ROBOTS.TXT", true)]
    [InlineData("/apix", false)]
    [InlineData("/uploadsx/a.webp", false)]
    [InlineData("/sitemap.xml.bak", false)]
    [InlineData("/", false)]
    public void Api_host_allow_list(string path, bool allowed) => Assert.Equal(allowed, ApiHostFilter.IsAllowed(path));

    [Fact]
    public async Task Forged_forwarded_for_cannot_dodge_the_limits_when_nothing_in_front_sets_it()
    {
        await using var f = Create(("ReverseProxy:TrustForwardedHeaders", "false"), ("RateLimits:GlobalPerMinute", "3"));
        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++)
        {
            var c = Client(f);
            c.DefaultRequestHeaders.Add("X-Forwarded-For", $"198.51.100.{i + 1}"); // a new "address" every time
            codes.Add((await c.GetAsync("/about")).StatusCode);
        }
        Assert.Contains(HttpStatusCode.TooManyRequests, codes);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("short", true)]
    [InlineData(Secret, false)]
    public void Short_secrets_stop_production_startup(string? secret, bool problem)
    {
        Assert.Equal(problem, FrontendGate.SecretProblem(secret, isDevelopment: false) is not null);
        Assert.Null(FrontendGate.SecretProblem("short", isDevelopment: true));
    }

    // ---------- Endpoints ----------

    [Fact]
    public async Task Category_pages_through_published_places_only()
    {
        await using var f = Create();
        await SeedPlacesAsync(f, 16);
        var c = Client(f);

        var page1 = await JsonAsync(c, "/api/v1/directory/health");
        var places = page1.GetProperty("places");
        Assert.Equal(16, places.GetProperty("total").GetInt32()); // the pending place is not counted
        Assert.Equal(2, places.GetProperty("pages").GetInt32());
        Assert.Equal(15, places.GetProperty("items").GetArrayLength());
        Assert.Equal("health", page1.GetProperty("category").GetProperty("slug").GetString());

        var page9 = await JsonAsync(c, "/api/v1/directory/health?p=9"); // out of range falls back to the last page
        Assert.Equal(2, page9.GetProperty("places").GetProperty("page").GetInt32());
        Assert.Equal(1, page9.GetProperty("places").GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Unknown_things_are_an_empty_404_not_the_html_page()
    {
        await using var f = Create();
        var c = Client(f);
        foreach (var url in new[] { "/api/v1/directory/no-such-slug", "/api/v1/places/999999", "/api/v1/nothing-here" })
        {
            var r = await c.GetAsync(url);
            Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
            Assert.DoesNotContain("<html", await r.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task Place_detail_hides_private_fields_and_pending_places()
    {
        await using var f = Create();
        var (published, pending) = await SeedPlacesAsync(f, 1);
        var c = Client(f);

        var r = await c.GetAsync($"/api/v1/places/{published.Id}");
        var body = await r.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("صيدلية رقم 00", body); // Arabic is sent as-is, not as \u escapes
        Assert.DoesNotContain("01099998888", body); // submitter's phone
        Assert.DoesNotContain("Secret Submitter", body);
        var place = JsonDocument.Parse(body).RootElement;
        Assert.Equal("010 1111 0000", place.GetProperty("card").GetProperty("phoneDisplay").GetString());
        Assert.Contains("LocalBusiness", place.GetProperty("jsonLd").GetString());

        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/places/{pending.Id}")).StatusCode);
    }

    [Fact]
    public async Task Search_matches_the_html_search()
    {
        await using var f = Create();
        await SeedPlacesAsync(f, 3);
        var c = Client(f);

        var r = await JsonAsync(c, "/api/v1/search?q=" + Uri.EscapeDataString("صيدلية"));
        Assert.True(r.GetProperty("searched").GetBoolean());
        Assert.Equal(3, r.GetProperty("placesTotal").GetInt32()); // the pending place is not found
        Assert.Equal("health", r.GetProperty("chips")[0].GetProperty("key").GetString());

        var empty = await JsonAsync(c, "/api/v1/search?q=a"); // one-letter words are ignored, like on the page
        Assert.False(empty.GetProperty("searched").GetBoolean());
    }

    [Fact]
    public async Task Properties_follow_the_feature_switch_and_send_enums_as_names()
    {
        await using var f = Create();
        var c = Client(f);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/v1/properties")).StatusCode); // off by default

        int id;
        using (var scope = f.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<FeatureService>().SetAsync(Features.Properties, true);
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = DateTime.UtcNow;
            var p = new Property
            {
                Purpose = ListingPurpose.Rent, Type = PropertyType.Apartment, Price = 5000, Size = 90,
                AreaId = db.Areas.First().Id, AdvertiserName = "x", AdvertiserPhone = "01000000000",
                Status = ListingStatus.Published, CreatedAt = now, UpdatedAt = now, PublishedAt = now, ExpiresAt = now.AddDays(20),
            };
            db.Properties.Add(p);
            await db.SaveChangesAsync();
            id = p.Id;
        }

        Assert.Equal(0, (await JsonAsync(c, "/api/v1/properties")).GetProperty("total").GetInt32()); // sale by default
        var rent = await JsonAsync(c, "/api/v1/properties?purpose=Rent");
        var card = rent.GetProperty("items")[0];
        Assert.Equal("Rent", card.GetProperty("purpose").GetString());
        Assert.Equal("5,000 جنيه شهرياً", card.GetProperty("priceText").GetString());

        var detail = await JsonAsync(c, $"/api/v1/properties/{id}");
        Assert.StartsWith("https://wa.me/2", detail.GetProperty("whatsAppLink").GetString());
    }

    [Fact]
    public async Task Suggestions_lists_public_ones_and_marks_this_visitors_votes()
    {
        await using var f = Create();
        int votedId;
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var shown = new Suggestion { Text = "خريطة للأماكن", IsPublic = true, Votes = 4, CreatedAt = DateTime.UtcNow };
            db.Suggestions.AddRange(shown, new Suggestion { Text = "لسه مخفي", IsPublic = false, CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
            votedId = shown.Id;
        }

        var c = Client(f);
        c.DefaultRequestHeaders.Add("Cookie", $"{VoteCookie.Name}={votedId}");
        var r = await JsonAsync(c, "/api/v1/suggestions");
        var options = r.GetProperty("options");
        Assert.Equal(1, options.GetArrayLength());
        Assert.True(options[0].GetProperty("voted").GetBoolean());
        Assert.Equal(4, r.GetProperty("totalVotes").GetInt32());
    }

    [Fact]
    public async Task Adding_a_suggestion_saves_it_hidden_and_refuses_empty_text()
    {
        await using var f = Create();
        var c = Client(f);
        var ok = await c.PostAsJsonAsync("/api/v1/suggestions", new { text = "  إضافة خريطة للأماكن  " });
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);

        var bad = await c.PostAsJsonAsync("/api/v1/suggestions", new { text = "اا" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.False(string.IsNullOrEmpty(JsonDocument.Parse(await bad.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetString()));

        using var scope = f.Services.CreateScope();
        var saved = scope.ServiceProvider.GetRequiredService<AppDbContext>().Suggestions.Single();
        Assert.Equal("إضافة خريطة للأماكن", saved.Text);
        Assert.False(saved.IsPublic);
    }

    [Fact]
    public async Task Adding_a_suggestion_needs_a_valid_spam_check_when_turnstile_is_on()
    {
        await using var f = Create(("Turnstile:SiteKey", "site"), ("Turnstile:SecretKey", "secret"));
        var r = await Client(f).PostAsJsonAsync("/api/v1/suggestions", new { text = "إضافة خريطة للأماكن" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode); // no token: refused before anything is saved
    }

    [Fact]
    public async Task Voting_toggles_and_returns_the_new_cookie_value()
    {
        await using var f = Create();
        int id;
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var s = new Suggestion { Text = "خريطة للأماكن", IsPublic = true, Votes = 2, CreatedAt = DateTime.UtcNow };
            db.Suggestions.Add(s);
            await db.SaveChangesAsync();
            id = s.Id;
        }

        var c = Client(f);
        var first = JsonDocument.Parse(await (await c.PostAsync($"/api/v1/suggestions/{id}/vote", null)).Content.ReadAsStringAsync()).RootElement;
        Assert.True(first.GetProperty("voted").GetBoolean());
        Assert.Equal(id.ToString(), first.GetProperty("cookie").GetString());

        var again = Client(f);
        again.DefaultRequestHeaders.Add("Cookie", $"{VoteCookie.Name}={id}");
        var second = JsonDocument.Parse(await (await again.PostAsync($"/api/v1/suggestions/{id}/vote", null)).Content.ReadAsStringAsync()).RootElement;
        Assert.False(second.GetProperty("voted").GetBoolean());
        Assert.Equal("", second.GetProperty("cookie").GetString());

        using var check = f.Services.CreateScope();
        Assert.Equal(2, check.ServiceProvider.GetRequiredService<AppDbContext>().Suggestions.Single().Votes); // +1 then -1
    }

    [Fact]
    public async Task Voting_on_a_hidden_or_missing_suggestion_is_404()
    {
        await using var f = Create();
        Assert.Equal(HttpStatusCode.NotFound, (await Client(f).PostAsync("/api/v1/suggestions/9999/vote", null)).StatusCode);
    }

    [Fact]
    public async Task Openapi_document_describes_the_api_in_development()
    {
        await using var f = Create();
        var doc = await JsonAsync(Client(f), "/openapi/v1.json");
        var paths = doc.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/api/v1/search", out _));
        Assert.True(paths.TryGetProperty("/api/v1/directory/{slug}", out _));
    }

    private sealed class FakeEnv : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
