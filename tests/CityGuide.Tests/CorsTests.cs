using System.Net;
using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CityGuide.Tests;

/// <summary>The browser-only frontend calls the API directly: CORS, the Origin guard and cross-site cookies.</summary>
public class CorsTests
{
    private const string Pages = "https://cityguide-web.pages.dev";
    private const string Foreign = "https://evil.example";

    private static WebApplicationFactory<Program> Create(params (string Key, string Value)[] settings) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.UseSetting("Database:InMemory", "true");
            b.UseSetting("Database:InMemoryName", Guid.NewGuid().ToString());
            b.UseSetting("Cors:AllowedOrigins:0", Pages);
            foreach (var (k, v) in settings) b.UseSetting(k, v);
        });

    private static HttpRequestMessage Req(HttpMethod m, string url, string? origin)
    {
        var r = new HttpRequestMessage(m, url);
        r.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 Chrome/120");
        if (origin is not null) r.Headers.TryAddWithoutValidation("Origin", origin);
        return r;
    }

    [Fact]
    public async Task Allowed_origin_gets_cors_headers_with_credentials()
    {
        await using var f = Create();
        var r = await f.CreateClient().SendAsync(Req(HttpMethod.Get, "/api/v1/site", Pages));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(Pages, r.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Equal("true", r.Headers.GetValues("Access-Control-Allow-Credentials").Single());
    }

    [Fact]
    public async Task Foreign_origin_gets_no_cors_headers()
    {
        await using var f = Create();
        var r = await f.CreateClient().SendAsync(Req(HttpMethod.Get, "/api/v1/site", Foreign));
        Assert.False(r.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Preflight_from_the_allowed_origin_is_answered()
    {
        await using var f = Create();
        var req = Req(HttpMethod.Options, "/api/v1/suggestions", Pages);
        req.Headers.TryAddWithoutValidation("Access-Control-Request-Method", "POST");
        req.Headers.TryAddWithoutValidation("Access-Control-Request-Headers", "content-type");
        var r = await f.CreateClient().SendAsync(req);
        Assert.True(r.IsSuccessStatusCode);
        Assert.Equal(Pages, r.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    [Fact]
    public async Task Post_from_a_foreign_origin_is_refused_but_from_ours_or_without_origin_passes()
    {
        await using var f = Create();
        var c = f.CreateClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await c.SendAsync(Req(HttpMethod.Post, "/api/v1/suggestions/9999/vote", Foreign))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.SendAsync(Req(HttpMethod.Post, "/api/v1/suggestions/9999/vote", Pages))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.SendAsync(Req(HttpMethod.Post, "/api/v1/suggestions/9999/vote", null))).StatusCode);
    }

    [Fact]
    public async Task Post_without_origin_but_with_the_admin_cookie_is_refused()
    {
        await using var f = Create();
        var req = Req(HttpMethod.Post, "/api/v1/suggestions/9999/vote", null);
        req.Headers.TryAddWithoutValidation("Cookie", "cg.admin=x");
        Assert.Equal(HttpStatusCode.Forbidden, (await f.CreateClient().SendAsync(req)).StatusCode);
    }

    [Theory]
    [InlineData("true", "samesite=none")]
    [InlineData("false", "samesite=lax")]
    public async Task The_vote_cookie_is_set_by_the_api_with_the_configured_SameSite(string crossSite, string expected)
    {
        await using var f = Create(("Cookies:CrossSite", crossSite));
        int id;
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var s = new Suggestion { Text = "فكرة", IsPublic = true, CreatedAt = DateTime.UtcNow };
            db.Suggestions.Add(s);
            await db.SaveChangesAsync();
            id = s.Id;
        }
        var r = await f.CreateClient().SendAsync(Req(HttpMethod.Post, $"/api/v1/suggestions/{id}/vote", Pages));
        var cookie = r.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(VoteCookie.Name + "="));
        Assert.Contains(expected, cookie.ToLowerInvariant());
        Assert.Contains("httponly", cookie.ToLowerInvariant());
    }
}
