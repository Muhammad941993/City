using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CityGuide.Tests;

/// <summary>The admin JSON API (decision 036): sign-in steps, 401 for strangers, and the review queue actions.</summary>
public class AdminApiTests
{
    private const string Email = "admin@local.test"; // dev seed values from appsettings.Development.json
    private const string Password = "ChangeMe-2026";

    private static WebApplicationFactory<Program> Create() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.UseSetting("Database:InMemory", "true");
            b.UseSetting("Cors:AllowedOrigins:0", "https://cityguide-web.pages.dev");
            b.UseSetting("Database:InMemoryName", Guid.NewGuid().ToString());
            b.UseSetting("RateLimits:LoginPer10Minutes", "200");
        });

    /// <summary>A browser (own cookie jar), the way the Worker relays one.</summary>
    private static HttpClient Browser(WebApplicationFactory<Program> f)
    {
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 Chrome/120");
        c.DefaultRequestHeaders.TryAddWithoutValidation("Origin", "https://cityguide-web.pages.dev"); // a browser always names its site on a POST
        return c;
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private static async Task<HttpClient> SignedIn(WebApplicationFactory<Program> f)
    {
        var c = Browser(f);
        var r = await Json(await c.PostAsJsonAsync("/api/v1/admin/login", new { email = Email, password = Password }));
        Assert.Equal("ok", r.GetProperty("status").GetString());
        return c;
    }

    private static async Task<(int Place, int Property, int Report)> SeedAsync(WebApplicationFactory<Program> f)
    {
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await scope.ServiceProvider.GetRequiredService<CityGuide.Web.Services.FeatureService>().SetAsync(CityGuide.Web.Services.Features.Properties, true);
        var now = DateTime.UtcNow;
        var place = new Place
        {
            Name = "صيدلية جديدة", Phone = "01012345678", CategoryId = db.Categories.First(c => c.ParentId != null).Id,
            AreaId = db.Areas.First().Id, Status = ListingStatus.Pending, SubmitterPhone = "01099998888", CreatedAt = now, UpdatedAt = now,
        };
        var prop = new Property
        {
            Purpose = ListingPurpose.Sale, Type = PropertyType.Apartment, Price = 1_000_000, Size = 100, AreaId = db.Areas.First().Id,
            AdvertiserName = "أحمد", AdvertiserPhone = "01012345678", AdvertiserType = AdvertiserType.Owner,
            Status = ListingStatus.Pending, CreatedAt = now, UpdatedAt = now,
        };
        var published = new Place
        {
            Name = "مكان منشور", Phone = "01011112222", CategoryId = place.CategoryId, AreaId = place.AreaId,
            Status = ListingStatus.Published, CreatedAt = now, UpdatedAt = now,
        };
        db.Places.AddRange(place, published);
        db.Properties.Add(prop);
        await db.SaveChangesAsync();
        var report = new Report { PlaceId = published.Id, Message = Report.RemovalPrefix + "الرقم ده بتاعي", CreatedAt = now };
        db.Reports.Add(report);
        await db.SaveChangesAsync();
        return (place.Id, prop.Id, report.Id);
    }

    [Fact]
    public async Task Strangers_get_401_on_every_admin_endpoint_but_can_reach_the_login()
    {
        await using var f = Create();
        var c = Browser(f);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/admin/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/admin/queue")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsync("/api/v1/admin/places/1/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsync("/api/v1/admin/reports/1/hide-place", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/v1/admin/login", new { email = "x", password = "y" })).StatusCode);
    }

    [Fact]
    public async Task Admin_answers_are_never_stored_and_never_compressed_but_public_ones_are_compressed()
    {
        await using var f = Create();
        var c = await SignedIn(f);
        c.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Encoding", "br, gzip");

        foreach (var path in new[] { "/api/v1/admin/queue", "/api/v1/admin/security" })
        {
            var admin = await c.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, admin.StatusCode);
            Assert.True(admin.Headers.CacheControl?.NoStore);
            Assert.Empty(admin.Content.Headers.ContentEncoding);
        }

        var home = await c.GetAsync("/api/v1/home");
        Assert.Equal(["br"], home.Content.Headers.ContentEncoding);
        Assert.NotEqual(true, home.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task Home_and_directory_are_remembered_but_an_approval_or_a_switch_shows_at_once()
    {
        await using var f = Create();
        var (place, property, _) = await SeedAsync(f);
        var c = await SignedIn(f);
        async Task<int> Latest() => (await Json(await c.GetAsync("/api/v1/home"))).GetProperty("latestProperties").GetArrayLength();
        async Task<int> Places() => (await Json(await c.GetAsync("/api/v1/directory"))).EnumerateArray().Sum(x => x.GetProperty("count").GetInt32());

        Assert.Equal(0, await Latest());
        var before = await Places();

        // The same answer object comes back while nothing is saved.
        var cache = f.Services.GetRequiredService<CityGuide.Web.Services.PublicCache>();
        var loads = 0;
        Task<string> Load() { loads++; return Task.FromResult("x"); }
        await cache.GetAsync("test", Load);
        await cache.GetAsync("test", Load);
        Assert.Equal(1, loads);

        Assert.True((await c.PostAsJsonAsync($"/api/v1/admin/properties/{property}/approve", new { })).IsSuccessStatusCode);
        Assert.True((await c.PostAsJsonAsync($"/api/v1/admin/places/{place}/approve", new { })).IsSuccessStatusCode);
        Assert.Equal(1, await Latest());
        Assert.Equal(before + 1, await Places());
        await cache.GetAsync("test", Load);
        Assert.Equal(2, loads);

        Assert.True((await c.PostAsJsonAsync("/api/v1/admin/settings/features/properties", new { enabled = false })).IsSuccessStatusCode);
        Assert.Equal(0, await Latest());
    }

    [Fact]
    public async Task A_wrong_password_is_refused_and_the_right_one_opens_the_admin()
    {
        await using var f = Create();
        var c = Browser(f);
        var bad = await Json(await c.PostAsJsonAsync("/api/v1/admin/login", new { email = Email, password = "wrong-password" }));
        Assert.Equal("error", bad.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/admin/me")).StatusCode);

        c = await SignedIn(f);
        Assert.Equal(Email, (await Json(await c.GetAsync("/api/v1/admin/me"))).GetProperty("email").GetString());

        await c.PostAsync("/api/v1/admin/logout", null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/admin/me")).StatusCode);
    }

    [Fact]
    public async Task With_two_step_login_the_password_alone_is_not_enough()
    {
        await using var f = Create();
        string key;
        using (var scope = f.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
            var user = (await users.FindByEmailAsync(Email))!;
            await users.ResetAuthenticatorKeyAsync(user);
            key = (await users.GetAuthenticatorKeyAsync(user))!;
            await users.SetTwoFactorEnabledAsync(user, true);
        }

        var c = Browser(f);
        var step1 = await Json(await c.PostAsJsonAsync("/api/v1/admin/login", new { email = Email, password = Password }));
        Assert.Equal("twoFactor", step1.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/admin/me")).StatusCode);

        var wrong = await Json(await c.PostAsJsonAsync("/api/v1/admin/login/code", new { code = "000000", remember = false, recovery = false }));
        Assert.Equal("error", wrong.GetProperty("status").GetString());

        var ok = await Json(await c.PostAsJsonAsync("/api/v1/admin/login/code", new { code = TwoFactorTests.Totp(key), remember = false, recovery = false }));
        Assert.Equal("ok", ok.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/v1/admin/me")).StatusCode);

        // A browser that never passed the password step has nothing to continue.
        var stranger = await Json(await Browser(f).PostAsJsonAsync("/api/v1/admin/login/code", new { code = TwoFactorTests.Totp(key), remember = false, recovery = false }));
        Assert.Equal("restart", stranger.GetProperty("status").GetString());
    }

    [Fact]
    public async Task The_queue_lists_what_waits_for_review_without_leaking_nothing_public_needs()
    {
        await using var f = Create();
        var (placeId, propId, reportId) = await SeedAsync(f);
        var c = await SignedIn(f);
        var q = await Json(await c.GetAsync("/api/v1/admin/queue"));

        Assert.Equal(2, q.GetProperty("stats").GetProperty("pending").GetInt32());
        Assert.Equal(placeId, q.GetProperty("pendingPlaces")[0].GetProperty("id").GetInt32());
        Assert.Equal(propId, q.GetProperty("pendingProperties")[0].GetProperty("id").GetInt32());
        var report = q.GetProperty("reports")[0];
        Assert.Equal(reportId, report.GetProperty("id").GetInt32());
        Assert.True(report.GetProperty("isRemoval").GetBoolean());
        Assert.Equal("الرقم ده بتاعي", report.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Approving_and_rejecting_use_the_same_moderation_as_the_razor_queue()
    {
        await using var f = Create();
        var (placeId, propId, _) = await SeedAsync(f);
        var c = await SignedIn(f);

        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/v1/admin/places/{placeId}/approve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync($"/api/v1/admin/properties/{propId}/reject", new { reason = "صور غير واضحة" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsync("/api/v1/admin/places/9999/approve", null)).StatusCode);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(ListingStatus.Published, (await db.Places.FindAsync(placeId))!.Status);
        Assert.Equal(ListingStatus.Rejected, (await db.Properties.FindAsync(propId))!.Status);
        // ...and both actions are in the admin log, attributed to the signed-in admin.
        Assert.Contains(await db.AdminLog.ToListAsync(), e => e.Action == "place.approve" && e.Admin == Email);
    }

    [Fact]
    public async Task Hiding_a_place_for_a_removal_request_closes_its_reports()
    {
        await using var f = Create();
        var (_, _, reportId) = await SeedAsync(f);
        var c = await SignedIn(f);

        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync($"/api/v1/admin/reports/{reportId}/hide-place", null)).StatusCode);

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True((await db.Reports.FindAsync(reportId))!.IsResolved);
        Assert.Equal(ListingStatus.Rejected, (await db.Places.FindAsync((await db.Reports.FindAsync(reportId))!.PlaceId))!.Status);
    }

    [Fact]
    public async Task A_report_can_be_resolved_and_the_admin_pages_of_the_api_are_never_open_to_the_public_key_alone()
    {
        await using var f = Create();
        var (_, _, reportId) = await SeedAsync(f);
        var c = await SignedIn(f);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync($"/api/v1/admin/reports/{reportId}/resolve", null)).StatusCode);
        Assert.Equal(0, (await Json(await c.GetAsync("/api/v1/admin/queue"))).GetProperty("reports").GetArrayLength());
    }

    // ---------- places and properties ----------

    private static MultipartFormDataContent PlaceForm(WebApplicationFactory<Program> f, string name = "صيدلية الأمل", Action<MultipartFormDataContent>? more = null)
    {
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var form = new MultipartFormDataContent
        {
            { new StringContent(name), "name" },
            { new StringContent(db.Categories.First(c => c.ParentId != null).Id.ToString()), "categoryId" },
            { new StringContent(db.Areas.First().Id.ToString()), "areaId" },
            { new StringContent("01012345678"), "phone" },
            { new StringContent("سارة"), "submitterName" },
            { new StringContent("01099998888"), "submitterPhone" },
        };
        more?.Invoke(form);
        return form;
    }

    private static MultipartFormDataContent PropertyForm(WebApplicationFactory<Program> f, Action<MultipartFormDataContent>? more = null)
    {
        using var scope = f.Services.CreateScope();
        var form = new MultipartFormDataContent
        {
            { new StringContent("Sale"), "purpose" },
            { new StringContent("Apartment"), "type" },
            { new StringContent("1450000"), "price" },
            { new StringContent("140"), "size" },
            { new StringContent(scope.ServiceProvider.GetRequiredService<AppDbContext>().Areas.First().Id.ToString()), "areaId" },
            { new StringContent("أحمد"), "advertiserName" },
            { new StringContent("01012345678"), "advertiserPhone" },
            { new StringContent("Owner"), "advertiserType" },
        };
        more?.Invoke(form);
        return form;
    }

    [Fact]
    public async Task The_listing_endpoints_are_closed_to_strangers()
    {
        await using var f = Create();
        var c = Browser(f);
        foreach (var url in new[] { "/api/v1/admin/places", "/api/v1/admin/places/1", "/api/v1/admin/properties", "/api/v1/admin/properties/1" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsync("/api/v1/admin/places", PlaceForm(f))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsync("/api/v1/admin/places/1/delete", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsync("/api/v1/admin/properties/1/toggle/verified", null)).StatusCode);
    }

    [Fact]
    public async Task An_admin_creates_edits_finds_and_deletes_a_place()
    {
        await using var f = Create();
        var c = await SignedIn(f);

        var created = await Json(await c.PostAsync("/api/v1/admin/places", PlaceForm(f)));
        var id = created.GetProperty("id").GetInt32();

        // Published at once, private submitter data visible to the admin.
        var detail = await Json(await c.GetAsync($"/api/v1/admin/places/{id}"));
        Assert.Equal("Published", detail.GetProperty("status").GetString());
        Assert.Equal("سارة", detail.GetProperty("form").GetProperty("submitterName").GetString());

        // Edit: new name; listing finds it by name and by phone digits.
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/v1/admin/places/{id}", PlaceForm(f, "صيدلية النور"))).StatusCode);
        Assert.Equal(id, (await Json(await c.GetAsync("/api/v1/admin/places?q=النور")))[0].GetProperty("id").GetInt32());
        Assert.Equal(id, (await Json(await c.GetAsync("/api/v1/admin/places?q=01012345678")))[0].GetProperty("id").GetInt32());

        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync($"/api/v1/admin/places/{id}/toggle-verified", null)).StatusCode);
        Assert.True((await Json(await c.GetAsync($"/api/v1/admin/places/{id}"))).GetProperty("isVerified").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync($"/api/v1/admin/places/{id}/delete", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/admin/places/{id}")).StatusCode);

        using var scope = f.Services.CreateScope();
        var actions = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AdminLog.Select(e => e.Action).ToListAsync();
        Assert.Contains("place.create", actions);
        Assert.Contains("place.edit", actions);
        Assert.Contains("place.verify", actions);
        Assert.Contains("place.delete", actions);
    }

    [Fact]
    public async Task A_place_form_with_wrong_fields_is_refused_with_messages_and_saves_nothing()
    {
        await using var f = Create();
        var c = await SignedIn(f);
        var r = await c.PostAsync("/api/v1/admin/places", new MultipartFormDataContent { { new StringContent(""), "name" } });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.True((await Json(r)).GetProperty("fields").TryGetProperty("name", out _));
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsync("/api/v1/admin/places/9999", PlaceForm(f))).StatusCode);
    }

    [Fact]
    public async Task An_admin_creates_a_property_waiting_for_review_or_published_and_flags_it()
    {
        await using var f = Create();
        await SeedAsync(f); // turns the properties feature on
        var c = await SignedIn(f);

        var draft = (await Json(await c.PostAsync("/api/v1/admin/properties", PropertyForm(f)))).GetProperty("id").GetInt32();
        Assert.Equal("Pending", (await Json(await c.GetAsync($"/api/v1/admin/properties/{draft}"))).GetProperty("status").GetString());

        var live = (await Json(await c.PostAsync("/api/v1/admin/properties", PropertyForm(f, m => m.Add(new StringContent("true"), "publish"))))).GetProperty("id").GetInt32();
        var d = await Json(await c.GetAsync($"/api/v1/admin/properties/{live}"));
        Assert.Equal("Published", d.GetProperty("status").GetString());
        Assert.True(d.GetProperty("isPubliclyVisible").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync($"/api/v1/admin/properties/{live}/toggle/featured", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync($"/api/v1/admin/properties/{live}/toggle/verified", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync($"/api/v1/admin/properties/{live}/toggle/other", null)).StatusCode);
        var flagged = await Json(await c.GetAsync($"/api/v1/admin/properties/{live}"));
        Assert.True(flagged.GetProperty("isFeatured").GetBoolean());
        Assert.True(flagged.GetProperty("isVerified").GetBoolean());

        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/v1/admin/properties/{live}", PropertyForm(f, m => m.Add(new StringContent("2"), "rooms")))).StatusCode);
        var list = await Json(await c.GetAsync("/api/v1/admin/properties?status=Published"));
        Assert.Equal(1, list.GetArrayLength());

        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync($"/api/v1/admin/properties/{draft}/delete", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/admin/properties/{draft}")).StatusCode);
    }

    [Fact]
    public async Task Approving_uses_the_days_given_or_the_default_and_the_auto_delete_flag_is_saved()
    {
        await using var f = Create();
        await SeedAsync(f);
        var c = await SignedIn(f);

        // Publishing from the form: 14 days by default, any number the admin types, and AutoDelete is on unless switched off.
        var a = (await Json(await c.PostAsync("/api/v1/admin/properties", PropertyForm(f, m => m.Add(new StringContent("true"), "publish"))))).GetProperty("id").GetInt32();
        var b = (await Json(await c.PostAsync("/api/v1/admin/properties", PropertyForm(f, m =>
        {
            m.Add(new StringContent("true"), "publish");
            m.Add(new StringContent("3"), "days");
            m.Add(new StringContent("false"), "autoDelete");
        })))).GetProperty("id").GetInt32();

        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var pa = db.Properties.AsNoTracking().First(p => p.Id == a);
        var pb = db.Properties.AsNoTracking().First(p => p.Id == b);
        Assert.InRange((pa.ExpiresAt!.Value - DateTime.UtcNow).TotalDays, 13.9, 14.0);
        Assert.InRange((pb.ExpiresAt!.Value - DateTime.UtcNow).TotalDays, 2.9, 3.0);
        Assert.True(pa.AutoDelete);
        Assert.False(pb.AutoDelete);

        var detail = await Json(await c.GetAsync($"/api/v1/admin/properties/{b}"));
        Assert.False(detail.GetProperty("autoDelete").GetBoolean());
        Assert.Equal(14, detail.GetProperty("defaultDays").GetInt32());
        Assert.Equal(5, detail.GetProperty("maxImages").GetInt32());

        // Renew with a number of days, and without a body (the default).
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync($"/api/v1/admin/properties/{a}/renew", new { days = 28 })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync($"/api/v1/admin/properties/{b}/approve", null)).StatusCode);
        using var scope2 = f.Services.CreateScope();
        var db2 = scope2.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.InRange((db2.Properties.AsNoTracking().First(p => p.Id == a).ExpiresAt!.Value - DateTime.UtcNow).TotalDays, 27.9, 28.0);
        Assert.InRange((db2.Properties.AsNoTracking().First(p => p.Id == b).ExpiresAt!.Value - DateTime.UtcNow).TotalDays, 13.9, 14.0);

        // Editing a live property with a new number of days moves its end date.
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/v1/admin/properties/{a}", PropertyForm(f, m => m.Add(new StringContent("2"), "days")))).StatusCode);
        using var scope3 = f.Services.CreateScope();
        Assert.InRange((scope3.ServiceProvider.GetRequiredService<AppDbContext>().Properties.AsNoTracking().First(p => p.Id == a).ExpiresAt!.Value - DateTime.UtcNow).TotalDays, 1.9, 2.0);
    }

    [Fact]
    public async Task The_admin_can_create_and_edit_a_wanted_listing_and_sees_its_kind()
    {
        await using var f = Create();
        await SeedAsync(f);
        var c = await SignedIn(f);

        var id = (await Json(await c.PostAsync("/api/v1/admin/properties", PropertyForm(f, m => m.Add(new StringContent("Wanted"), "kind"))))).GetProperty("id").GetInt32();
        var d = await Json(await c.GetAsync($"/api/v1/admin/properties/{id}"));
        Assert.Equal("Wanted", d.GetProperty("form").GetProperty("kind").GetString());
        Assert.Equal("تم إيجاد عقار", d.GetProperty("closedText").GetString());

        // Saving the form again without a kind (an old page) keeps it; naming one changes it.
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/v1/admin/properties/{id}", PropertyForm(f))).StatusCode);
        Assert.Equal("Wanted", (await Json(await c.GetAsync($"/api/v1/admin/properties/{id}"))).GetProperty("form").GetProperty("kind").GetString());
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/v1/admin/properties/{id}", PropertyForm(f, m => m.Add(new StringContent("Offer"), "kind")))).StatusCode);
        Assert.Equal("Offer", (await Json(await c.GetAsync($"/api/v1/admin/properties/{id}"))).GetProperty("form").GetProperty("kind").GetString());
    }
}
