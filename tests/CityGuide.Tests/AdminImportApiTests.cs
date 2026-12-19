using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CityGuide.Tests;

/// <summary>The CSV import as JSON: preview, confirm once, undo (decision 038).</summary>
public class AdminImportApiTests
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

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private static MultipartFormDataContent Csv(string text)
    {
        var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray()), "file", "places.csv");
        return form;
    }

    [Fact]
    public async Task Strangers_are_refused()
    {
        await using var f = Create();
        var c = Browser(f);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/admin/import")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsync("/api/v1/admin/import/preview", Csv("name"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/v1/admin/import/confirm", new { token = "x" })).StatusCode);
    }

    [Fact]
    public async Task A_file_is_previewed_then_imported_once_and_can_be_undone()
    {
        await using var f = Create();
        var c = Browser(f);
        await c.PostAsJsonAsync("/api/v1/admin/login", new { email = Email, password = Password });

        var info = await Json(await c.GetAsync("/api/v1/admin/import"));
        var category = info.GetProperty("categories")[0].GetProperty("name").GetString();
        var area = info.GetProperty("areas")[0].GetString();
        Assert.Equal(0, info.GetProperty("batches").GetArrayLength());

        var template = await Json(await c.GetAsync("/api/v1/admin/import/template"));
        Assert.Equal("places-template.csv", template.GetProperty("fileName").GetString());
        Assert.StartsWith("﻿name,category", template.GetProperty("content").GetString());

        var header = "name,category,sub-category,area,phone,whatsapp,address,description,24 hours,opens,closes,verified\r\n";
        var csv = header
            + $"محل أول,{category},,{area},01011112222,,,,no,09:00,17:00,no\r\n"
            + $"محل تاني,{category},,{area},01033334444,,,,yes,,,no\r\n"
            + $"محل غلط,تصنيف مش موجود,,{area},01055556666,,,,no,09:00,17:00,no\r\n";

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsync("/api/v1/admin/import/preview", new MultipartFormDataContent())).StatusCode);

        var preview = await Json(await c.PostAsync("/api/v1/admin/import/preview", Csv(csv)));
        Assert.Equal(2, preview.GetProperty("validCount").GetInt32());
        Assert.Equal(1, preview.GetProperty("errorCount").GetInt32());
        Assert.Equal(1, preview.GetProperty("issues").GetArrayLength());
        var token = preview.GetProperty("token").GetString();
        Assert.False(string.IsNullOrEmpty(token));
        // Nothing is saved while previewing.
        Assert.Equal(0, (await Json(await c.GetAsync("/api/v1/admin/places?q=محل"))).GetArrayLength());

        var done = await c.PostAsJsonAsync("/api/v1/admin/import/confirm", new { token });
        Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        Assert.Contains("2", (await Json(done)).GetProperty("message").GetString());
        // The same token cannot import twice.
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/v1/admin/import/confirm", new { token })).StatusCode);
        Assert.Equal(2, (await Json(await c.GetAsync("/api/v1/admin/places?q=محل"))).GetArrayLength());

        var batch = (await Json(await c.GetAsync("/api/v1/admin/import"))).GetProperty("batches")[0].GetProperty("batchId").GetString();
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsync($"/api/v1/admin/import/undo/{batch}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsync($"/api/v1/admin/import/undo/{batch}", null)).StatusCode);
        Assert.Equal(0, (await Json(await c.GetAsync("/api/v1/admin/places?q=محل"))).GetArrayLength());
    }

    [Fact]
    public async Task A_file_with_nothing_valid_gets_no_token()
    {
        await using var f = Create();
        var c = Browser(f);
        await c.PostAsJsonAsync("/api/v1/admin/login", new { email = Email, password = Password });
        var preview = await Json(await c.PostAsync("/api/v1/admin/import/preview", Csv("not,the,right,columns\r\n1,2,3,4\r\n")));
        Assert.Equal(JsonValueKind.Null, preview.GetProperty("token").ValueKind);
        Assert.Equal(0, preview.GetProperty("validCount").GetInt32());
    }
}
