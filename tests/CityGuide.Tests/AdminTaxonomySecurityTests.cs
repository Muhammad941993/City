using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CityGuide.Tests;

/// <summary>Admin categories/areas and the 2-step login switch as JSON (decision 038).</summary>
public class AdminTaxonomySecurityTests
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

    private static HttpClient Browser(WebApplicationFactory<Program> f)
    {
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 Chrome/120");
        c.DefaultRequestHeaders.TryAddWithoutValidation("Origin", "https://cityguide-web.pages.dev"); // a browser always names its site on a POST
        return c;
    }

    private static async Task<HttpClient> SignedIn(WebApplicationFactory<Program> f)
    {
        var c = Browser(f);
        var r = await Json(await c.PostAsJsonAsync("/api/v1/admin/login", new { email = Email, password = Password }));
        Assert.Equal("ok", r.GetProperty("status").GetString());
        return c;
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    [Fact]
    public async Task Strangers_are_refused()
    {
        await using var f = Create();
        var c = Browser(f);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/admin/taxonomy")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/v1/admin/areas", new { name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/admin/security")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/v1/admin/security/disable", new { password = Password, code = "1" })).StatusCode);
    }

    [Fact]
    public async Task Areas_can_be_added_renamed_and_deleted_unless_in_use()
    {
        await using var f = Create();
        var c = await SignedIn(f);

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/v1/admin/areas", new { name = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/v1/admin/areas", new { name = "حي الأمل" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/v1/admin/areas", new { name = "حي الأمل" })).StatusCode); // duplicate

        var t = await Json(await c.GetAsync("/api/v1/admin/taxonomy"));
        var area = t.GetProperty("areas").EnumerateArray().First(a => a.GetProperty("name").GetString() == "حي الأمل");
        var id = area.GetProperty("id").GetInt32();
        Assert.False(area.GetProperty("inUse").GetBoolean());

        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/v1/admin/areas/{id}", new { name = "حي السلام", sortOrder = 50 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync("/api/v1/admin/areas/99999", new { name = "x", sortOrder = 1 })).StatusCode);

        // An area with a place cannot be deleted.
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Places.Add(new Place
            {
                Name = "مكان", Phone = "01012345678", CategoryId = db.Categories.First(x => x.ParentId != null).Id, AreaId = id,
                Status = ListingStatus.Published, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync($"/api/v1/admin/areas/{id}/delete", null)).StatusCode);

        // A free one can.
        await c.PostAsJsonAsync("/api/v1/admin/areas", new { name = "منطقة فاضية" });
        var free = (await Json(await c.GetAsync("/api/v1/admin/taxonomy"))).GetProperty("areas").EnumerateArray()
            .First(a => a.GetProperty("name").GetString() == "منطقة فاضية").GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/v1/admin/areas/{free}/delete", null)).StatusCode);
    }

    [Fact]
    public async Task Categories_follow_the_slug_icon_and_delete_rules()
    {
        await using var f = Create();
        var c = await SignedIn(f);

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/v1/admin/categories", new { name = "حيوانات", slug = "Bad Slug!" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/v1/admin/categories", new { name = "حيوانات", slug = "pets", icon = "paw" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/v1/admin/categories", new { name = "تاني", slug = "pets" })).StatusCode);

        var cats = (await Json(await c.GetAsync("/api/v1/admin/taxonomy"))).GetProperty("categories").EnumerateArray().ToList();
        var pets = cats.First(x => x.GetProperty("slug").GetString() == "pets");
        Assert.Equal("paw", pets.GetProperty("icon").GetString());
        var petsId = pets.GetProperty("id").GetInt32();

        // A sub-category copies the parent's icon and gets a generated slug.
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/v1/admin/categories", new { name = "بياطرة", parentId = petsId })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/v1/admin/categories", new { name = "x", parentId = 99999 })).StatusCode);
        cats = (await Json(await c.GetAsync("/api/v1/admin/taxonomy"))).GetProperty("categories").EnumerateArray().ToList();
        var sub = cats.First(x => x.GetProperty("name").GetString() == "بياطرة");
        Assert.Equal("pets-1", sub.GetProperty("slug").GetString());
        Assert.Equal("paw", sub.GetProperty("icon").GetString());
        Assert.True(cats.First(x => x.GetProperty("id").GetInt32() == petsId).GetProperty("hasChildren").GetBoolean());

        // The parent cannot go while it has a child; an unknown icon on update is ignored.
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync($"/api/v1/admin/categories/{petsId}/delete", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync($"/api/v1/admin/categories/{petsId}", new { name = "حيوانات أليفة", icon = "nope", sortOrder = 40 })).StatusCode);
        Assert.Equal("paw", (await Json(await c.GetAsync("/api/v1/admin/taxonomy"))).GetProperty("categories").EnumerateArray()
            .First(x => x.GetProperty("id").GetInt32() == petsId).GetProperty("icon").GetString());

        var subId = sub.GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/v1/admin/categories/{subId}/delete", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/v1/admin/categories/{petsId}/delete", null)).StatusCode);
    }

    [Fact]
    public async Task Two_step_login_can_be_turned_on_with_a_code_and_off_with_password_and_code()
    {
        await using var f = Create();
        var c = await SignedIn(f);

        var s = await Json(await c.GetAsync("/api/v1/admin/security"));
        Assert.False(s.GetProperty("enabled").GetBoolean());
        var key = s.GetProperty("sharedKey").GetString()!.Replace(" ", "");
        Assert.StartsWith("data:image", s.GetProperty("qrUri").GetString());

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/v1/admin/security/enable", new { code = "000000" })).StatusCode);
        var on = await c.PostAsJsonAsync("/api/v1/admin/security/enable", new { code = TwoFactorTests.Totp(key) });
        Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        Assert.Equal(10, (await Json(on)).GetProperty("recoveryCodes").GetArrayLength());

        s = await Json(await c.GetAsync("/api/v1/admin/security"));
        Assert.True(s.GetProperty("enabled").GetBoolean());
        Assert.Equal(10, s.GetProperty("recoveryLeft").GetInt32());
        Assert.Equal(JsonValueKind.Null, s.GetProperty("sharedKey").ValueKind);
        // Still signed in after turning it on (the cookie was refreshed).
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/api/v1/admin/me")).StatusCode);

        // Turning it off needs both the password and a current code.
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/v1/admin/security/disable", new { password = "wrong", code = TwoFactorTests.Totp(key) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/v1/admin/security/disable", new { password = Password, code = "000000" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/v1/admin/security/disable", new { password = Password, code = TwoFactorTests.Totp(key) })).StatusCode);
        Assert.False((await Json(await c.GetAsync("/api/v1/admin/security"))).GetProperty("enabled").GetBoolean());
    }
}
