using System.Net;
using System.Text.Json;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CityGuide.Tests;

public class TextCleanTests
{
    [Theory]
    [InlineData("a\0b", "ab")]                        // NUL: PostgreSQL refuses it
    [InlineData("a\u0001\u0007\u001Bb", "ab")]        // other control characters
    [InlineData("a\u007Fb\u0085c", "abc")]            // DEL and a C1 control
    [InlineData("\u202Eevil\u202C", "evil")]          // direction override: text that displays backwards
    [InlineData("x\u2066y\u2069", "xy")]              // isolates
    [InlineData("\uFEFFname", "name")]                // byte-order mark
    [InlineData("بيت 🏠 ‎عربي‏", "بيت 🏠 ‎عربي‏")]       // Arabic, emoji (a real pair) and the harmless direction marks stay
    public void Basic_removes_what_is_dangerous_and_keeps_honest_text(string input, string expected) =>
        Assert.Equal(expected, TextClean.Basic(input));

    [Fact]
    public void A_lone_surrogate_is_removed_but_a_real_pair_stays()
    {
        // built at run time: a compiler would turn a lone surrogate written in the source into a replacement character
        Assert.Equal("badhalf", TextClean.Basic("bad" + '\uD800' + "half"));
        Assert.Equal("badhalf", TextClean.Basic("bad" + '\uDC00' + "half"));
        Assert.Equal("x🏠y", TextClean.Basic("x" + char.ConvertFromUtf32(0x1F3E0) + "y"));
    }

    [Fact]
    public void Line_makes_one_clean_line()
    {
        Assert.Equal("a b c", TextClean.Line("  a\r\nb\t\tc \n"));
        Assert.Equal("line1 Set-Cookie: pwned=1", TextClean.Line("line1\r\nSet-Cookie: pwned=1")); // no header splitting
        Assert.Equal("", TextClean.Line(null));
        Assert.Equal("", TextClean.Line(" \0 \r\n "));
    }

    [Fact]
    public void Block_keeps_paragraphs_but_not_runs_of_empty_lines()
    {
        Assert.Equal("one\ntwo\n\nthree", TextClean.Block("\r\none\r\ntwo\r\n\r\n\r\n\r\n\r\nthree\0  "));
    }

    [Fact]
    public void Search_words_are_limited_in_number_and_length()
    {
        var terms = Queries.Terms(new string('ا', 5000) + " " + string.Join(' ', Enumerable.Repeat("صيدلية", 50)));
        Assert.True(terms.Length <= 5);
        Assert.All(terms, t => Assert.True(t.Length <= Queries.MaxTermLength));
        Assert.Empty(Queries.Terms("\0 \u202E"));
    }

    [Fact]
    public async Task A_NUL_in_a_JSON_body_is_refused_with_400_before_it_reaches_the_database()
    {
        await using var f = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.UseSetting("Database:InMemory", "true");
            b.UseSetting("Database:InMemoryName", Guid.NewGuid().ToString());
            b.UseSetting("Cors:AllowedOrigins:0", "http://localhost");
        });
        var c = f.CreateClient();
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 Chrome/120");
        c.DefaultRequestHeaders.TryAddWithoutValidation("Origin", "http://localhost");
        foreach (var body in new[] { "{\"email\":\"a\\u0000b\",\"password\":\"x\"}", "{\"email\":\"a\\U0000b\",\"password\":\"x\"}" })
        {
            var r = await c.PostAsync("/api/v1/admin/login", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        }
        // An honest body still goes through untouched (the body is put back for the endpoint).
        var ok = await c.PostAsync("/api/v1/admin/login", new StringContent("{\"email\":\"nobody@example.org\",\"password\":\"x\"}", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Contains("\"error\"", await ok.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Garbage_in_the_address_is_a_400_or_404_never_a_500_with_the_production_binding_setting()
    {
        // In production a request that cannot be bound (a letter where a number belongs) is answered 400 at once; only in Development
        // is it thrown as an exception for the debugging page. This test turns that development behaviour off, as production has it.
        await using var f = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.UseSetting("Database:InMemory", "true");
            b.UseSetting("Database:InMemoryName", Guid.NewGuid().ToString());
            b.ConfigureServices(s => Microsoft.Extensions.DependencyInjection.OptionsServiceCollectionExtensions.Configure<Microsoft.AspNetCore.Routing.RouteHandlerOptions>(s, o => o.ThrowOnBadRequest = false));
        });
        var c = f.CreateClient();
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 Chrome/120");

        foreach (var url in new[] { "/api/v1/properties?purpose=%27%3B%20DROP", "/api/v1/properties?minPrice=abc", "/api/v1/properties?area=99999999999999999999", "/api/v1/properties?kind=x&sort=y&p=-9", "/api/v1/search?q=%00", "/api/v1/places/abc", "/api/v1/places/99999999999" })
        {
            var r = await c.GetAsync(url);
            Assert.True(r.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.OK, $"{url} answered {(int)r.StatusCode}");
            Assert.True((int)r.StatusCode < 500, url);
        }
    }
}
