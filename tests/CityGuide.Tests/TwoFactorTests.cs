using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CityGuide.Tests;

public class TwoFactorTests
{
    private const string Browser = "Mozilla/5.0 (Windows NT 10.0; Win64) Chrome/120 Safari/537.36";
    private const string Email = "admin@local.test";      // dev seed values from appsettings.Development.json
    private const string Password = "ChangeMe-2026";

    // ---- helpers -------------------------------------------------------------------------

    /// <summary>RFC 6238 code (SHA-1, 30 s step, 6 digits) from a base32 key, like an authenticator app.</summary>
    internal static string Totp(string base32Key, DateTime? at = null, int stepOffset = 0)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = string.Concat(base32Key.Replace(" ", "").ToUpperInvariant().TrimEnd('=').Select(c => Convert.ToString(alphabet.IndexOf(c), 2).PadLeft(5, '0')));
        var key = Enumerable.Range(0, bits.Length / 8).Select(i => Convert.ToByte(bits.Substring(i * 8, 8), 2)).ToArray();
        var step = (long)((at ?? DateTime.UtcNow) - DateTime.UnixEpoch).TotalSeconds / 30 + stepOffset;
        var msg = BitConverter.GetBytes(step); Array.Reverse(msg);
        var hash = HMACSHA1.HashData(key, msg);
        var o = hash[^1] & 0xF;
        var bin = ((hash[o] & 0x7F) << 24) | (hash[o + 1] << 16) | (hash[o + 2] << 8) | hash[o + 3];
        return (bin % 1_000_000).ToString("D6");
    }

    private static WebApplicationFactory<Program> Create() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.UseSetting("Database:InMemory", "true");
            b.UseSetting("Database:InMemoryName", Guid.NewGuid().ToString());
            b.UseSetting("RateLimits:LoginPer10Minutes", "200");
        });

    /// <summary>A browser: its own cookie jar.</summary>
    private static HttpClient NewBrowser(WebApplicationFactory<Program> f)
    {
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", Browser);
        return c;
    }

    private static async Task<(HttpResponseMessage Response, string Html)> Get(HttpClient c, string url)
    {
        var r = await c.GetAsync(url);
        return (r, await r.Content.ReadAsStringAsync());
    }

    private static async Task<HttpResponseMessage> Post(HttpClient c, string pageUrl, string postUrl, params (string, string)[] fields)
    {
        var (_, html) = await Get(c, pageUrl);
        var token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        var form = fields.Select(f => new KeyValuePair<string, string>(f.Item1, f.Item2))
            .Append(new("__RequestVerificationToken", token));
        return await c.PostAsync(postUrl, new FormUrlEncodedContent(form));
    }

    private static Task<HttpResponseMessage> PasswordLogin(HttpClient c, string password = Password) =>
        Post(c, "/admin/login", "/admin/login", ("email", Email), ("password", password));

    /// <summary>Logs in, turns 2-step on, returns the key and the recovery codes.</summary>
    private static async Task<(string Key, List<string> Recovery)> EnableAsync(WebApplicationFactory<Program> f)
    {
        var c = NewBrowser(f);
        Assert.Equal(HttpStatusCode.Redirect, (await PasswordLogin(c)).StatusCode);

        var (page, html) = await Get(c, "/admin/security");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var key = Regex.Match(html, "id=\"shared-key\"[^>]*>([^<]+)<").Groups[1].Value.Trim();
        Assert.NotEmpty(key);
        Assert.Contains("data:image/png;base64,", html);

        var wrong = await Post(c, "/admin/security", "/admin/security?handler=Enable", ("code", "000000"));
        Assert.Contains("الكود غلط", await wrong.Content.ReadAsStringAsync());

        var ok = await Post(c, "/admin/security", "/admin/security?handler=Enable", ("code", Totp(key)));
        var body = await ok.Content.ReadAsStringAsync();
        var codes = Regex.Matches(body, "<code class=\"recovery\">([^<]+)</code>").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(TwoFactor.RecoveryCodeCount, codes.Count);
        return (key, codes);
    }

    // ---- unit ----------------------------------------------------------------------------

    [Fact]
    public void Totp_helper_matches_the_RFC_6238_test_vector()
    {
        // RFC 6238 appendix B: key "12345678901234567890", T=59s -> 94287082 (8 digits), so 287082 in 6 digits.
        const string base32 = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";
        Assert.Equal("287082", Totp(base32, DateTime.UnixEpoch.AddSeconds(59)));
    }

    [Fact]
    public void Key_and_uri_helpers()
    {
        Assert.Equal("abcd efgh ij", TwoFactor.FormatKey("ABCDEFGHIJ"));
        var uri = TwoFactor.OtpUri("a@b.test", "ABC");
        Assert.StartsWith("otpauth://totp/CityGuide:a%40b.test?secret=ABC&issuer=CityGuide", uri);
        Assert.StartsWith("data:image/png;base64,", TwoFactor.QrDataUri(uri));
        Assert.Equal("123456", TwoFactor.CleanCode(" 123 456 "));
        Assert.Equal("123456", TwoFactor.CleanCode("123-456"));
    }

    // ---- through the real app ------------------------------------------------------------

    [Fact]
    public async Task Login_without_2_step_is_unchanged_and_security_page_needs_login()
    {
        await using var f = Create();
        var anon = await NewBrowser(f).GetAsync("/admin/security");
        Assert.Equal(HttpStatusCode.Redirect, anon.StatusCode);

        var c = NewBrowser(f);
        var r = await PasswordLogin(c);
        Assert.Equal("/admin", r.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/admin/security")).StatusCode);
    }

    [Fact]
    public async Task Code_page_without_a_password_step_goes_back_to_login()
    {
        await using var f = Create();
        var r = await NewBrowser(f).GetAsync("/admin/login/code");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains("/admin/login", r.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Password_alone_is_not_enough_once_2_step_is_on_and_a_code_finishes_login()
    {
        await using var f = Create();
        var (key, _) = await EnableAsync(f);

        var c = NewBrowser(f);
        var step1 = await PasswordLogin(c);
        Assert.Contains("/admin/login/code", step1.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.Redirect, (await c.GetAsync("/admin")).StatusCode); // still not logged in

        var wrong = await Post(c, "/admin/login/code", "/admin/login/code", ("code", "000000"));
        Assert.Equal(HttpStatusCode.OK, wrong.StatusCode);
        Assert.Contains("الكود غلط", await wrong.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Redirect, (await c.GetAsync("/admin")).StatusCode);

        var good = await Post(c, "/admin/login/code", "/admin/login/code", ("code", Totp(key)));
        Assert.Equal("/admin", good.Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync("/admin")).StatusCode);
    }

    [Fact]
    public async Task A_wrong_password_never_reaches_the_code_step()
    {
        await using var f = Create();
        await EnableAsync(f);
        var r = await PasswordLogin(NewBrowser(f), "not-the-password");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("غلط", await r.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_recovery_code_works_once()
    {
        await using var f = Create();
        var (_, recovery) = await EnableAsync(f);

        var c1 = NewBrowser(f);
        await PasswordLogin(c1);
        var ok = await Post(c1, "/admin/login/code?recovery=true", "/admin/login/code?recovery=true", ("code", recovery[0]));
        Assert.Equal("/admin", ok.Headers.Location!.OriginalString);

        var c2 = NewBrowser(f);
        await PasswordLogin(c2);
        var reuse = await Post(c2, "/admin/login/code?recovery=true", "/admin/login/code?recovery=true", ("code", recovery[0]));
        Assert.Equal(HttpStatusCode.OK, reuse.StatusCode);
        Assert.Contains("اتستخدم", await reuse.Content.ReadAsStringAsync());

        var other = await Post(c2, "/admin/login/code?recovery=true", "/admin/login/code?recovery=true", ("code", recovery[1]));
        Assert.Equal("/admin", other.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Repeated_wrong_codes_lock_the_account()
    {
        await using var f = Create();
        var (key, _) = await EnableAsync(f);

        var c = NewBrowser(f);
        await PasswordLogin(c);
        for (var i = 0; i < 5; i++)
            await Post(c, "/admin/login/code", "/admin/login/code", ("code", "000000"));

        var late = await Post(c, "/admin/login/code", "/admin/login/code", ("code", Totp(key)));
        Assert.Equal(HttpStatusCode.OK, late.StatusCode); // even the right code is refused while locked
        Assert.Contains("اتقفل", await late.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Turning_it_off_needs_the_password_and_a_code()
    {
        await using var f = Create();
        var (key, _) = await EnableAsync(f);

        var c = NewBrowser(f);
        await PasswordLogin(c);
        await Post(c, "/admin/login/code", "/admin/login/code", ("code", Totp(key)));

        var badPassword = await Post(c, "/admin/security", "/admin/security?handler=Disable", ("password", "nope"), ("code", Totp(key)));
        Assert.Contains("غلط", await badPassword.Content.ReadAsStringAsync());
        var badCode = await Post(c, "/admin/security", "/admin/security?handler=Disable", ("password", Password), ("code", "000000"));
        Assert.Contains("غلط", await badCode.Content.ReadAsStringAsync());

        var off = await Post(c, "/admin/security", "/admin/security?handler=Disable", ("password", Password), ("code", Totp(key)));
        Assert.Equal(HttpStatusCode.Redirect, off.StatusCode);

        // password alone logs in again, and the old key is gone
        var again = NewBrowser(f);
        Assert.Equal("/admin", (await PasswordLogin(again)).Headers.Location!.OriginalString);
        var (_, html) = await Get(again, "/admin/security");
        var newKey = Regex.Match(html, "id=\"shared-key\"[^>]*>([^<]+)<").Groups[1].Value.Trim();
        Assert.NotEqual(key.Replace(" ", ""), newKey.Replace(" ", ""));
    }
}
