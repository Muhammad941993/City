using System.Net;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CityGuide.Tests;

public class HealthTests
{
    private sealed class Down(bool throwInstead = false, bool hang = false) : IDbHealth
    {
        public async Task<bool> IsUpAsync(CancellationToken ct)
        {
            if (throwInstead) throw new InvalidOperationException("Host=db.internal;Password=secret");
            if (hang) await Task.Delay(Timeout.Infinite, ct);
            return false;
        }
    }

    private static WebApplicationFactory<Program> Create(IDbHealth? health = null, params (string Key, string Value)[] settings) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.UseSetting("Database:InMemory", "true");
            b.UseSetting("Database:InMemoryName", Guid.NewGuid().ToString());
            foreach (var (k, v) in settings) b.UseSetting(k, v);
            if (health is not null)
                b.ConfigureServices(s => s.Replace(ServiceDescriptor.Scoped(_ => health)));
        });

    private static HttpClient Client(WebApplicationFactory<Program> f, string? userAgent = "Mozilla/5.0 Chrome/120")
    {
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        c.DefaultRequestHeaders.UserAgent.Clear();
        if (userAgent is not null) c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", userAgent);
        return c;
    }

    [Fact]
    public async Task Healthy_database_answers_200_ok_and_is_never_cached()
    {
        await using var f = Create();
        var r = await Client(f).GetAsync("/healthz");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("ok", await r.Content.ReadAsStringAsync());
        Assert.Contains("no-store", r.Headers.CacheControl!.ToString());
        Assert.StartsWith("text/plain", r.Content.Headers.ContentType!.ToString());
    }

    [Fact]
    public async Task Head_requests_work_for_monitors_that_use_them()
    {
        await using var f = Create();
        var r = await Client(f).SendAsync(new HttpRequestMessage(HttpMethod.Head, "/healthz"));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    [Theory]
    [InlineData(false, false)] // database says no
    [InlineData(true, false)]  // check throws (with a "secret" in the message)
    [InlineData(false, true)]  // check hangs past the 5 second timeout
    public async Task Database_trouble_answers_503_with_no_details(bool throws, bool hangs)
    {
        await using var f = Create(new Down(throws, hangs));
        var started = DateTime.UtcNow;
        var r = await Client(f).GetAsync("/healthz");
        var body = await r.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
        Assert.Equal("unavailable", body);
        Assert.DoesNotContain("secret", body);
        Assert.Contains("no-store", r.Headers.CacheControl!.ToString());
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(15));
    }

    [Fact]
    public async Task Health_check_is_not_rate_limited_but_normal_pages_still_are()
    {
        await using var f = Create(null, ("RateLimits:GlobalPerMinute", "3"));
        var c = Client(f);

        for (var i = 0; i < 20; i++)
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/healthz")).StatusCode);

        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 6; i++) codes.Add((await c.GetAsync("/about")).StatusCode);
        Assert.Contains(HttpStatusCode.TooManyRequests, codes);

        // even after the page bucket is exhausted the monitor still gets through
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/healthz")).StatusCode);
    }

    [Theory]
    [InlineData("curl/8.5.0")]
    [InlineData("python-requests/2.31")]
    [InlineData(null)]
    public async Task Health_check_is_not_bot_filtered_but_pages_are(string? userAgent)
    {
        await using var f = Create();
        var c = Client(f, userAgent);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/healthz")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/about")).StatusCode);
    }
}
