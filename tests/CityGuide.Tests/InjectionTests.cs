using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace CityGuide.Tests;

/// <summary>
/// Hostile input through every field a visitor or the admin can type into: SQL, HTML/script, header (CR/LF), NUL and
/// direction-override characters, spreadsheet formulas, path tricks, absurd lengths. Nothing may fail with a server error,
/// change other data, or come back unescaped, and stored text is cleaned of control characters.
/// </summary>
public class InjectionTests
{
    private const string Origin = "https://cityguide-web.pages.dev";
    private const string Email = "admin@local.test"; // dev seed values from appsettings.Development.json
    private const string Password = "ChangeMe-2026";

    public static readonly string[] Payloads =
    [
        "' OR '1'='1",
        "'; DROP TABLE \"Places\"; --",
        "\" OR \"\"=\"",
        "1; SELECT pg_sleep(5)--",
        "<script>alert(1)</script>",
        "\"><img src=x onerror=alert(1)>",
        "</script><script>alert(1)</script>",
        "javascript:alert(1)",
        "{{7*7}} ${7*7} #{7*7}",
        "../../etc/passwd",
        "a\0b",
        "line1\r\nSet-Cookie: pwned=1",
        "=cmd|' /C calc'!A0",
        "@SUM(1+1)",
        "\u202Eevil\u202C",
    ];

    public static IEnumerable<object[]> Each => Payloads.Select(p => new object[] { p });

    private static WebApplicationFactory<Program> Create() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.UseSetting("Database:InMemory", "true");
            b.UseSetting("Database:InMemoryName", Guid.NewGuid().ToString());
            b.UseSetting("Cors:AllowedOrigins:0", Origin);
            foreach (var k in new[] { "GlobalPerMinute", "SearchPerMinute", "DirectoryPerMinute", "SubmitPerHour", "SuggestionAddPerHour", "SuggestionVotePerHour", "LoginPer10Minutes" })
                b.UseSetting($"RateLimits:{k}", "100000");
        });

    private static HttpClient Browser(WebApplicationFactory<Program> f)
    {
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 Chrome/120");
        c.DefaultRequestHeaders.TryAddWithoutValidation("Origin", Origin);
        return c;
    }

    private static async Task<HttpClient> SignedIn(WebApplicationFactory<Program> f)
    {
        var c = Browser(f);
        var r = await c.PostAsJsonAsync("/api/v1/admin/login", new { email = Email, password = Password });
        Assert.Equal("ok", JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty("status").GetString());
        return c;
    }

    private static void NoServerError(HttpResponseMessage r, string what) =>
        Assert.True((int)r.StatusCode < 500, $"{what} answered {(int)r.StatusCode}");

    private static async Task EnableAsync(WebApplicationFactory<Program> f, params string[] features)
    {
        using var scope = f.Services.CreateScope();
        var svc = scope.ServiceProvider.GetRequiredService<FeatureService>();
        foreach (var k in features) await svc.SetAsync(k, true);
    }

    private static byte[] Png()
    {
        using var bmp = new SKBitmap(32, 24);
        bmp.Erase(SKColors.Teal);
        using var img = SKImage.FromBitmap(bmp);
        return img.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    private static bool HasForbiddenChars(string? s) =>
        s is not null && s.Any(c => c == '\0' || (c < ' ' && c != '\n' && c != '\t') || c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069');

    private static async Task<(Category Cat, Area Area)> FirstTaxonomyAsync(WebApplicationFactory<Program> f)
    {
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (await db.Categories.FirstAsync(c => c.ParentId != null), await db.Areas.FirstAsync());
    }

    private static MultipartFormDataContent PlaceForm(Category cat, Area area, string name = "محل", string? address = null, string? description = null,
        string? submitter = null, string? mapUrl = null)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(name), "name" },
            { new StringContent(cat.Id.ToString()), "categoryId" },
            { new StringContent(area.Id.ToString()), "areaId" },
            { new StringContent("01012345678"), "phone" },
        };
        if (address is not null) form.Add(new StringContent(address), "address");
        if (description is not null) form.Add(new StringContent(description), "description");
        if (submitter is not null) form.Add(new StringContent(submitter), "submitterName");
        if (mapUrl is not null) form.Add(new StringContent(mapUrl), "mapUrl");
        return form;
    }

    private static MultipartFormDataContent PropertyForm(Area area, string name = "أحمد", string? description = null, params (string Key, string Value)[] extra)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent("Sale"), "purpose" },
            { new StringContent("Apartment"), "type" },
            { new StringContent("1450000"), "price" },
            { new StringContent("140"), "size" },
            { new StringContent(area.Id.ToString()), "areaId" },
            { new StringContent(name), "advertiserName" },
            { new StringContent("01012345678"), "advertiserPhone" },
            { new StringContent("Owner"), "advertiserType" },
        };
        if (description is not null) form.Add(new StringContent(description), "description");
        foreach (var (k, v) in extra) form.Add(new StringContent(v), k);
        return form;
    }

    // ---------- visitor forms ----------

    [Theory]
    [MemberData(nameof(Each))]
    public async Task Place_form_text_fields_survive_hostile_text_and_are_stored_clean(string payload)
    {
        await using var f = Create();
        var (cat, area) = await FirstTaxonomyAsync(f);
        var r = await Browser(f).PostAsync("/api/v1/places", PlaceForm(cat, area, name: "محل " + payload, address: payload, description: payload, submitter: payload));
        NoServerError(r, "place form");

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(await db.Categories.CountAsync(), await db.Categories.CountAsync()); // tables are still there
        foreach (var p in await db.Places.Where(p => p.Status == ListingStatus.Pending).ToListAsync())
        {
            Assert.False(HasForbiddenChars(p.Name), "name");
            Assert.False(HasForbiddenChars(p.Address), "address");
            Assert.False(HasForbiddenChars(p.Description), "description");
            Assert.False(HasForbiddenChars(p.SubmitterName), "submitter name");
            Assert.DoesNotContain('\n', p.Name);
            Assert.DoesNotContain('\r', p.Address ?? "");
        }
    }

    [Theory]
    [MemberData(nameof(Each))]
    public async Task Property_form_text_fields_survive_hostile_text_and_are_stored_clean(string payload)
    {
        await using var f = Create();
        await EnableAsync(f, Features.Properties);
        var (_, area) = await FirstTaxonomyAsync(f);
        var r = await Browser(f).PostAsync("/api/v1/properties", PropertyForm(area, name: "أحمد " + payload, description: payload));
        NoServerError(r, "property form");

        using var scope = f.Services.CreateScope();
        foreach (var p in await scope.ServiceProvider.GetRequiredService<AppDbContext>().Properties.ToListAsync())
        {
            Assert.False(HasForbiddenChars(p.AdvertiserName), "advertiser name");
            Assert.False(HasForbiddenChars(p.Description), "description");
            Assert.DoesNotContain('\n', p.AdvertiserName);
        }
    }

    [Theory]
    [MemberData(nameof(Each))]
    public async Task Reports_and_suggestions_survive_hostile_text_and_are_stored_clean(string payload)
    {
        await using var f = Create();
        await EnableAsync(f, Features.Properties, Features.Suggestions);
        var (cat, area) = await FirstTaxonomyAsync(f);
        int placeId;
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var p = new Place { Name = "محل", Phone = "01012345678", CategoryId = cat.Id, AreaId = area.Id, Status = ListingStatus.Published, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
            db.Places.Add(p);
            await db.SaveChangesAsync();
            placeId = p.Id;
        }
        var c = Browser(f);
        NoServerError(await c.PostAsJsonAsync($"/api/v1/places/{placeId}/report", new { message = "غلط " + payload, removal = false, turnstileToken = "" }), "report");
        NoServerError(await c.PostAsJsonAsync("/api/v1/suggestions", new { text = "اقتراح جديد " + payload, turnstileToken = "" }), "suggestion");

        using var scope2 = f.Services.CreateScope();
        var db2 = scope2.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var rep in await db2.Reports.ToListAsync()) Assert.False(HasForbiddenChars(rep.Message), "report message");
        foreach (var s in await db2.Suggestions.ToListAsync()) Assert.False(HasForbiddenChars(s.Text), "suggestion text");
    }

    [Fact]
    public async Task Absurdly_long_text_is_cut_or_refused_never_a_server_error()
    {
        await using var f = Create();
        await EnableAsync(f, Features.Properties, Features.Suggestions);
        var (cat, area) = await FirstTaxonomyAsync(f);
        var c = Browser(f);
        var huge = new string('ا', 300_000);

        var place = await c.PostAsync("/api/v1/places", PlaceForm(cat, area, name: huge, address: huge, description: huge));
        Assert.Contains(place.StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.RequestEntityTooLarge });
        var property = await c.PostAsync("/api/v1/properties", PropertyForm(area, name: huge, description: huge));
        Assert.Contains(property.StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.RequestEntityTooLarge });
        NoServerError(await c.PostAsJsonAsync("/api/v1/suggestions", new { text = huge, turnstileToken = "" }), "suggestion");

        // A body over the 2 MB default limit is turned away before it is read.
        var tooBig = await c.PostAsJsonAsync("/api/v1/suggestions", new { text = new string('x', 3 * 1024 * 1024), turnstileToken = "" });
        Assert.True(tooBig.StatusCode is HttpStatusCode.RequestEntityTooLarge or HttpStatusCode.BadRequest, $"got {(int)tooBig.StatusCode}");

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Empty(db.Places.Where(p => p.Status == ListingStatus.Pending));
        Assert.Empty(db.Properties);
    }

    [Fact]
    public async Task A_visitor_cannot_set_fields_that_only_the_admin_controls()
    {
        await using var f = Create();
        await EnableAsync(f, Features.Properties);
        var (cat, area) = await FirstTaxonomyAsync(f);
        var c = Browser(f);

        var prop = PropertyForm(area, extra: [("status", "Published"), ("isFeatured", "true"), ("isVerified", "true"), ("autoDelete", "false"),
            ("days", "365"), ("publish", "true"), ("expiresAt", "2099-01-01"), ("id", "1"), ("createdAt", "2000-01-01")]);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync("/api/v1/properties", prop)).StatusCode);

        var place = PlaceForm(cat, area);
        place.Add(new StringContent("Published"), "status");
        place.Add(new StringContent("true"), "isVerified");
        place.Add(new StringContent("1"), "editOfPlaceId");
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync("/api/v1/places", place)).StatusCode);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var p = await db.Properties.SingleAsync();
        Assert.Equal(ListingStatus.Pending, p.Status);
        Assert.False(p.IsFeatured);
        Assert.False(p.IsVerified);
        Assert.True(p.AutoDelete);
        Assert.Null(p.ExpiresAt);
        Assert.True(p.CreatedAt > new DateTime(2020, 1, 1));
        var pl = await db.Places.SingleAsync(x => x.Status == ListingStatus.Pending);
        Assert.False(pl.IsVerified);
        Assert.Null(pl.EditOfPlaceId);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("http://evil.example")]
    [InlineData("//evil.example")]
    [InlineData("vbscript:msgbox(1)")]
    public async Task Map_links_must_be_https_so_javascript_and_data_links_are_refused(string link)
    {
        await using var f = Create();
        await EnableAsync(f, Features.Properties);
        var (cat, area) = await FirstTaxonomyAsync(f);
        var place = await Browser(f).PostAsync("/api/v1/places", PlaceForm(cat, area, mapUrl: link));
        Assert.Equal(HttpStatusCode.BadRequest, place.StatusCode);
        var prop = await Browser(f).PostAsync("/api/v1/properties", PropertyForm(area, extra: [("mapUrl", link)]));
        Assert.Equal(HttpStatusCode.BadRequest, prop.StatusCode);
    }

    // ---------- reading: search, filters, output ----------

    [Theory]
    [MemberData(nameof(Each))]
    public async Task Search_and_filters_treat_hostile_text_as_plain_text(string payload)
    {
        await using var f = Create();
        await EnableAsync(f, Features.Properties);
        var (cat, area) = await FirstTaxonomyAsync(f);
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Places.Add(new Place { Name = "صيدلية الأمل", Phone = "01012345678", CategoryId = cat.Id, AreaId = area.Id, Status = ListingStatus.Published, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        var c = Browser(f);
        var q = Uri.EscapeDataString(payload);
        var urls = new List<string> { $"/api/v1/search?q={q}", $"/api/v1/search?q={q}&cat={q}", $"/api/v1/properties?type={q}&area={q}&sort={q}&kind={q}&purpose={q}&minPrice={q}&p={q}" };
        if (!payload.Contains('\0')) urls.Add($"/api/v1/directory/{q}"); // a NUL in the address is turned away by the server itself (see the next test); the test client cannot even send it
        foreach (var url in urls)
        {
            var r = await c.GetAsync(url);
            NoServerError(r, url);
            if (payload.Contains('\0') && url.Contains('?')) Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode); // NUL in a query string: refused at the door
        }
        var found = await c.GetAsync($"/api/v1/search?q={q}");
        if (found.StatusCode == HttpStatusCode.OK)
            Assert.Equal(0, JsonDocument.Parse(await found.Content.ReadAsStringAsync()).RootElement.GetProperty("placesTotal").GetInt32());

        using var scope2 = f.Services.CreateScope();
        Assert.Equal(1, await scope2.ServiceProvider.GetRequiredService<AppDbContext>().Places.CountAsync(p => p.Status == ListingStatus.Published && p.Name == "صيدلية الأمل"));
    }

    [Theory]
    [InlineData("%%")]
    [InlineData("__")]
    [InlineData("\\\\")]
    [InlineData("صي%")]
    [InlineData("%مل")]
    public async Task Like_wildcards_in_a_search_are_taken_literally(string term)
    {
        await using var f = Create();
        var (cat, area) = await FirstTaxonomyAsync(f);
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Places.Add(new Place { Name = "صيدلية الأمل", Phone = "01012345678", CategoryId = cat.Id, AreaId = area.Id, Status = ListingStatus.Published, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        var r = await Browser(f).GetAsync($"/api/v1/search?q={Uri.EscapeDataString(term)}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(0, JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty("placesTotal").GetInt32());
    }

    [Fact]
    public async Task A_NUL_character_in_the_address_or_query_is_refused_with_400()
    {
        await using var f = Create();
        var c = Browser(f);
        foreach (var url in new[] { "/api/v1/search?q=%00", "/api/v1/search?q=a%00b&cat=%00", "/api/v1/properties?type=%00", "/api/v1/directory?x=%00" })
            Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task A_huge_search_is_answered_quickly_and_not_as_a_server_error()
    {
        await using var f = Create();
        var c = Browser(f);
        var started = DateTime.UtcNow;
        foreach (var q in new[] { new string('ا', 5000), string.Join(' ', Enumerable.Repeat("صيدلية", 2000)), new string('%', 5000) })
            NoServerError(await c.GetAsync($"/api/v1/search?q={Uri.EscapeDataString(q)}"), "long search");
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(20));
    }

    [Fact]
    public async Task Hostile_text_in_stored_data_comes_back_as_escaped_json_never_as_markup()
    {
        await using var f = Create();
        await EnableAsync(f, Features.Properties);
        var (cat, area) = await FirstTaxonomyAsync(f);
        int placeId, propId;
        const string evil = "</script><script>alert(1)</script><img src=x onerror=alert(1)>";
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = DateTime.UtcNow;
            var p = new Place { Name = evil, Description = evil, Address = evil, Phone = "01012345678", CategoryId = cat.Id, AreaId = area.Id, Status = ListingStatus.Published, CreatedAt = now, UpdatedAt = now };
            var pr = new Property { Description = evil, AdvertiserName = evil, AdvertiserPhone = "01012345678", Type = PropertyType.Apartment, Size = 100, Price = 1, AreaId = area.Id, CreatedAt = now, UpdatedAt = now };
            ListingRules.Approve(pr, now);
            db.Places.Add(p);
            db.Properties.Add(pr);
            await db.SaveChangesAsync();
            (placeId, propId) = (p.Id, pr.Id);
        }
        var c = Browser(f);
        foreach (var url in new[] { $"/api/v1/places/{placeId}", $"/api/v1/properties/{propId}", "/api/v1/properties", "/api/v1/search?q=script" })
        {
            var r = await c.GetAsync(url);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            Assert.Equal("application/json", r.Content.Headers.ContentType?.MediaType);
            Assert.Contains("nosniff", r.Headers.TryGetValues("X-Content-Type-Options", out var h) ? string.Join(",", h) : "");
            var body = await r.Content.ReadAsStringAsync();
            Assert.DoesNotContain("<script", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<img", body, StringComparison.OrdinalIgnoreCase);
            JsonDocument.Parse(body); // still valid JSON
        }
    }

    // ---------- admin inputs ----------

    [Theory]
    [MemberData(nameof(Each))]
    public async Task Admin_text_inputs_survive_hostile_text(string payload)
    {
        await using var f = Create();
        var c = await SignedIn(f);

        NoServerError(await c.PostAsJsonAsync("/api/v1/admin/settings/city", new { value = payload }), "city name");
        NoServerError(await c.PostAsJsonAsync("/api/v1/admin/settings/whatsapp", new { value = payload }), "whatsapp");
        NoServerError(await c.PostAsJsonAsync("/api/v1/admin/areas", new { name = payload, sortOrder = 1 }), "area");
        NoServerError(await c.PostAsJsonAsync("/api/v1/admin/categories", new { name = payload, slug = payload, icon = payload, sortOrder = 1 }), "category");
        NoServerError(await c.PostAsJsonAsync("/api/v1/admin/places/1/reject", new { reason = payload }), "reject reason");
        NoServerError(await c.PostAsJsonAsync("/api/v1/admin/properties/1/reject", new { reason = payload }), "reject reason");
        NoServerError(await c.PostAsJsonAsync("/api/v1/admin/security/disable", new { password = payload, code = payload }), "2fa disable");
        NoServerError(await c.PostAsJsonAsync("/api/v1/admin/security/enable", new { code = payload }), "2fa enable");
        NoServerError(await c.PostAsJsonAsync("/api/v1/admin/import/confirm", new { token = payload }), "import token");
        NoServerError(await c.GetAsync($"/api/v1/admin/log?action={Uri.EscapeDataString(payload)}&p={Uri.EscapeDataString(payload)}"), "log filter");
        NoServerError(await c.GetAsync($"/api/v1/admin/places?q={Uri.EscapeDataString(payload)}&status={Uri.EscapeDataString(payload)}"), "places filter");
        NoServerError(await c.GetAsync($"/api/v1/admin/properties?q={Uri.EscapeDataString(payload)}&status={Uri.EscapeDataString(payload)}"), "properties filter");

        // What the admin saved is shown to visitors as plain data.
        var site = await Browser(f).GetStringAsync("/api/v1/site");
        Assert.DoesNotContain("<script", site, StringComparison.OrdinalIgnoreCase);
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var a in await db.Areas.ToListAsync()) Assert.False(HasForbiddenChars(a.Name), "area name");
        foreach (var cat in await db.Categories.ToListAsync()) Assert.False(HasForbiddenChars(cat.Name), "category name");
        Assert.False(HasForbiddenChars((await db.SiteSettings.FindAsync("CityName"))?.Value), "city name");
    }

    [Fact]
    public async Task The_login_form_treats_hostile_text_as_a_wrong_password_not_an_error()
    {
        await using var f = Create();
        var c = Browser(f);
        foreach (var payload in Payloads)
        {
            var r = await c.PostAsJsonAsync("/api/v1/admin/login", new { email = payload, password = payload });
            NoServerError(r, "login");
            if (r.StatusCode == HttpStatusCode.BadRequest) continue; // a NUL is turned away at the door
            Assert.NotEqual("ok", JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty("status").GetString());
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/admin/queue")).StatusCode);
        // The classic bypass: the admin's email with a SQL comment instead of the password.
        var bypass = await c.PostAsJsonAsync("/api/v1/admin/login", new { email = $"{Email}'--", password = "x" });
        Assert.NotEqual("ok", JsonDocument.Parse(await bypass.Content.ReadAsStringAsync()).RootElement.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/admin/queue")).StatusCode);
    }

    [Fact]
    public async Task Spreadsheet_formulas_and_markup_in_an_imported_file_are_stored_as_plain_text()
    {
        await using var f = Create();
        var c = await SignedIn(f);
        var info = JsonDocument.Parse(await c.GetStringAsync("/api/v1/admin/import")).RootElement;
        var category = info.GetProperty("categories")[0].GetProperty("name").GetString();
        var area = info.GetProperty("areas")[0].GetString();
        var header = "name,category,sub-category,area,phone,whatsapp,address,description,24 hours,opens,closes,verified\r\n";
        var csv = header
            + $"\"=cmd|' /C calc'!A0\",{category},,{area},01011112222,,\"<script>alert(1)</script>\",\"'; DROP TABLE Places; --\",no,09:00,17:00,no\r\n"
            + $"\"@SUM(1+1)\",{category},,{area},01033334444,,\"a\0b\",\"\u202Eevil\",no,09:00,17:00,no\r\n";
        var form = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "file", "x.csv" } };
        var preview = await c.PostAsync("/api/v1/admin/import/preview", form);
        NoServerError(preview, "import preview");
        var token = JsonDocument.Parse(await preview.Content.ReadAsStringAsync()).RootElement.GetProperty("token").GetString();
        if (token is not null)
            NoServerError(await c.PostAsJsonAsync("/api/v1/admin/import/confirm", new { token }), "import confirm");

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var p in await db.Places.ToListAsync())
        {
            Assert.False(HasForbiddenChars(p.Name), "imported name");
            Assert.False(HasForbiddenChars(p.Address), "imported address");
            Assert.False(HasForbiddenChars(p.Description), "imported description");
        }
        Assert.True(await db.Categories.AnyAsync()); // nothing was dropped
    }

    // ---------- files and paths ----------

    [Theory]
    [InlineData("/uploads/..%2f..%2fappsettings.json")]
    [InlineData("/uploads/%2e%2e/%2e%2e/appsettings.json")]
    [InlineData("/uploads/../appsettings.json")]
    [InlineData("/uploads/..\\..\\appsettings.json")]
    [InlineData("/uploads/%252e%252e/appsettings.json")]
    [InlineData("/App_Data/keys/key.xml")]
    [InlineData("/appsettings.json")]
    [InlineData("/web.config")]
    public async Task Server_files_cannot_be_reached_through_the_uploads_address_or_directly(string path)
    {
        await using var f = Create();
        var r = await Browser(f).GetAsync(path);
        Assert.NotEqual(HttpStatusCode.OK, r.StatusCode);
        Assert.True((int)r.StatusCode < 500, $"{path} answered {(int)r.StatusCode}");
    }

    [Fact]
    public async Task Uploaded_files_are_re_encoded_renamed_and_anything_that_is_not_an_image_is_refused()
    {
        await using var f = Create();
        await EnableAsync(f, Features.Properties);
        var (_, area) = await FirstTaxonomyAsync(f);
        var c = Browser(f);

        // Not images, whatever their name or claimed type says.
        foreach (var (bytes, name, type) in new[]
        {
            (Encoding.UTF8.GetBytes("<html><script>alert(1)</script></html>"), "a.png", "image/png"),
            (Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' onload='alert(1)'/>"), "a.svg", "image/svg+xml"),
            (Encoding.UTF8.GetBytes("<?php system($_GET['c']); ?>"), "shell.php.png", "image/png"),
            (new byte[] { 0x4D, 0x5A, 0x90, 0x00 }, "x.exe", "application/octet-stream"),
        })
        {
            var form = PropertyForm(area);
            form.Add(new ByteArrayContent(bytes) { Headers = { ContentType = new(type) } }, "images", name);
            var r = await c.PostAsync("/api/v1/properties", form);
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        }

        // An empty file is simply "no photo" (photos are optional): nothing is stored for it.
        var empty = PropertyForm(area);
        empty.Add(new ByteArrayContent(Array.Empty<byte>()) { Headers = { ContentType = new("image/png") } }, "images", "empty.png");
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync("/api/v1/properties", empty)).StatusCode);
        using (var scope0 = f.Services.CreateScope())
            Assert.Empty(scope0.ServiceProvider.GetRequiredService<AppDbContext>().PropertyImages);

        // A real image with a hostile file name is stored under a random name and re-encoded as WebP.
        var good = PropertyForm(area);
        good.Add(new ByteArrayContent(Png()) { Headers = { ContentType = new("image/png") } }, "images", "../../../evil<script>.png");
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync("/api/v1/properties", good)).StatusCode);
        using var scope = f.Services.CreateScope();
        var image = await scope.ServiceProvider.GetRequiredService<AppDbContext>().PropertyImages.SingleAsync();
        Assert.Matches(new Regex("^[0-9a-f]{32}$"), image.FileName);
    }

    [Fact]
    public async Task Table_names_stay_intact_after_all_the_hostile_requests_of_a_busy_site()
    {
        await using var f = Create();
        await EnableAsync(f, Features.Properties, Features.Suggestions);
        var (cat, area) = await FirstTaxonomyAsync(f);
        var c = Browser(f);
        foreach (var p in Payloads)
        {
            NoServerError(await c.PostAsync("/api/v1/places", PlaceForm(cat, area, name: p + " محل")), "place");
            NoServerError(await c.GetAsync($"/api/v1/search?q={Uri.EscapeDataString(p)}"), "search");
        }
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.Categories.CountAsync() > 5);
        Assert.True(await db.Areas.CountAsync() > 0);
        Assert.True(await db.Places.CountAsync() >= 3); // the emergency numbers are still there
    }
}
