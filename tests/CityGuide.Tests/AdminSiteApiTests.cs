using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CityGuide.Tests;

/// <summary>Admin suggestions, action log and settings as JSON (decision 038).</summary>
public class AdminSiteApiTests
{
    private const string Email = "admin@local.test";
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

    private static async Task<HttpClient> SignedIn(WebApplicationFactory<Program> f)
    {
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 Chrome/120");
        c.DefaultRequestHeaders.TryAddWithoutValidation("Origin", "https://cityguide-web.pages.dev"); // a browser always names its site on a POST
        var r = await c.PostAsJsonAsync("/api/v1/admin/login", new { email = Email, password = Password });
        Assert.Equal("ok", JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty("status").GetString());
        return c;
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private static async Task<int[]> SeedSuggestionsAsync(WebApplicationFactory<Program> f)
    {
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;
        var rows = new[]
        {
            new Suggestion { Text = "اقتراح جديد أول", CreatedAt = now },
            new Suggestion { Text = "اقتراح جديد تاني", CreatedAt = now.AddMinutes(-5) },
            new Suggestion { Text = "اقتراح منشور", IsPublic = true, Votes = 7, CreatedAt = now.AddDays(-1) },
            new Suggestion { Text = "اقتراح مخفي قديم", CreatedAt = now.AddDays(-40) },
        };
        db.Suggestions.AddRange(rows);
        await db.SaveChangesAsync();
        return rows.Select(r => r.Id).ToArray();
    }

    [Fact]
    public async Task Strangers_cannot_reach_suggestions_log_or_settings()
    {
        await using var f = Create();
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 Chrome/120");
        c.DefaultRequestHeaders.TryAddWithoutValidation("Origin", "https://cityguide-web.pages.dev"); // a browser always names its site on a POST
        foreach (var path in new[] { "/api/v1/admin/suggestions", "/api/v1/admin/log", "/api/v1/admin/settings" })
            Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsync("/api/v1/admin/suggestions/purge-old", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/v1/admin/settings/city", new { value = "x" })).StatusCode);
    }

    [Fact]
    public async Task Suggestions_can_be_filtered_published_hidden_deleted_and_purged()
    {
        await using var f = Create();
        var ids = await SeedSuggestionsAsync(f);
        var c = await SignedIn(f);

        var list = await Json(await c.GetAsync("/api/v1/admin/suggestions"));
        Assert.Equal("new", list.GetProperty("tab").GetString());
        Assert.Equal(3, list.GetProperty("newCount").GetInt32());
        Assert.Equal(1, list.GetProperty("publicCount").GetInt32());
        Assert.Equal(3, list.GetProperty("items").GetArrayLength());

        var byVotes = await Json(await c.GetAsync("/api/v1/admin/suggestions?tab=all&sort=votes"));
        Assert.Equal(4, byVotes.GetProperty("items").GetArrayLength());
        Assert.Equal(7, byVotes.GetProperty("items")[0].GetProperty("votes").GetInt32());

        // An unknown tab falls back to the default view.
        Assert.Equal("new", (await Json(await c.GetAsync("/api/v1/admin/suggestions?tab=zzz"))).GetProperty("tab").GetString());

        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/v1/admin/suggestions/{ids[0]}/publish", null)).StatusCode);
        Assert.Equal(2, (await Json(await c.GetAsync("/api/v1/admin/suggestions?tab=public"))).GetProperty("items").GetArrayLength());
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/v1/admin/suggestions/{ids[0]}/hide", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsync("/api/v1/admin/suggestions/99999/delete", null)).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/v1/admin/suggestions/bulk", new { action = "publish", ids = new int[0] })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/v1/admin/suggestions/bulk", new { action = "explode", ids = new[] { ids[1] } })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/v1/admin/suggestions/bulk", new { action = "publish", ids = new[] { ids[0], ids[1] } })).StatusCode);
        Assert.Equal(3, (await Json(await c.GetAsync("/api/v1/admin/suggestions?tab=public"))).GetProperty("items").GetArrayLength());

        // Purge removes only hidden suggestions older than 30 days.
        var purge = await Json(await c.PostAsync("/api/v1/admin/suggestions/purge-old", null));
        Assert.Contains("1", purge.GetProperty("message").GetString());
        Assert.Equal(3, (await Json(await c.GetAsync("/api/v1/admin/suggestions?tab=all"))).GetProperty("items").GetArrayLength());

        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/v1/admin/suggestions/bulk", new { action = "delete", ids = new[] { ids[0] } })).StatusCode);
        Assert.Equal(2, (await Json(await c.GetAsync("/api/v1/admin/suggestions?tab=all"))).GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task The_log_shows_admin_actions_newest_first_and_can_filter_by_action()
    {
        await using var f = Create();
        var c = await SignedIn(f);
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.AdminLog.AddRange(
                new AdminLogEntry { At = DateTime.UtcNow.AddMinutes(-2), Admin = "a@x.test", Action = "place.create", TargetType = "Place", TargetId = 5, Summary = "إضافة" },
                new AdminLogEntry { At = DateTime.UtcNow.AddMinutes(-1), Admin = "a@x.test", Action = "property.delete", Summary = "حذف" });
            await db.SaveChangesAsync();
        }

        var all = await Json(await c.GetAsync("/api/v1/admin/log"));
        Assert.Equal(2, all.GetProperty("total").GetInt32());
        Assert.Equal("property.delete", all.GetProperty("items")[0].GetProperty("action").GetString());
        Assert.True(all.GetProperty("actions").GetArrayLength() > 5);

        var places = await Json(await c.GetAsync("/api/v1/admin/log?action=place.create"));
        Assert.Equal(1, places.GetProperty("items").GetArrayLength());
        Assert.Equal("/admin/places/edit/5", places.GetProperty("items")[0].GetProperty("targetUrl").GetString());

        // A page past the end is clamped, not an error.
        Assert.Equal(1, (await Json(await c.GetAsync("/api/v1/admin/log?p=99"))).GetProperty("page").GetInt32());
    }

    [Fact]
    public async Task Settings_change_the_city_name_whatsapp_number_and_feature_switches()
    {
        await using var f = Create();
        var c = await SignedIn(f);

        var s = await Json(await c.GetAsync("/api/v1/admin/settings"));
        Assert.Equal(3, s.GetProperty("features").GetArrayLength());

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/v1/admin/settings/city", new { value = "  " })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/v1/admin/settings/city", new { value = "الإسماعيلية" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/v1/admin/settings/whatsapp", new { value = "123" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/v1/admin/settings/whatsapp", new { value = "01012345678" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/v1/admin/settings/features/properties", new { enabled = true })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync("/api/v1/admin/settings/features/nope", new { enabled = true })).StatusCode);

        s = await Json(await c.GetAsync("/api/v1/admin/settings"));
        Assert.Equal("الإسماعيلية", s.GetProperty("cityName").GetString());
        Assert.Equal("01012345678", s.GetProperty("whatsApp").GetString());
        Assert.True(s.GetProperty("features").EnumerateArray().First(x => x.GetProperty("key").GetString() == "properties").GetProperty("enabled").GetBoolean());

        // The public site info follows at once.
        Assert.Equal("الإسماعيلية", (await Json(await c.GetAsync("/api/v1/site"))).GetProperty("cityName").GetString());
    }

    [Fact]
    public async Task The_photo_limit_and_default_days_are_admin_settings_with_limits()
    {
        await using var f = Create();
        var c = await SignedIn(f);

        var s = await Json(await c.GetAsync("/api/v1/admin/settings"));
        Assert.Equal(5, s.GetProperty("maxPropertyPhotos").GetInt32());
        Assert.Equal(14, s.GetProperty("defaultPropertyDays").GetInt32());

        foreach (var bad in new[] { "0", "11", "x", "" })
            Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/v1/admin/settings/max-property-photos", new { value = bad })).StatusCode);
        foreach (var bad in new[] { "0", "366", "x" })
            Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/v1/admin/settings/default-property-days", new { value = bad })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/v1/admin/settings/max-property-photos", new { value = "8" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/v1/admin/settings/default-property-days", new { value = "21" })).StatusCode);

        s = await Json(await c.GetAsync("/api/v1/admin/settings"));
        Assert.Equal(8, s.GetProperty("maxPropertyPhotos").GetInt32());
        Assert.Equal(21, s.GetProperty("defaultPropertyDays").GetInt32());

        // The public add-property form asks for the new limit.
        await c.PostAsJsonAsync("/api/v1/admin/settings/features/properties", new { enabled = true });
        var options = await Json(await c.GetAsync("/api/v1/forms/property"));
        Assert.Equal(8, options.GetProperty("maxImages").GetInt32());
    }
}
