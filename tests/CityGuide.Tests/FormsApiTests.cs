using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace CityGuide.Tests;

/// <summary>The public forms of the JSON API (decision 034): reports, add place, add property.</summary>
public class FormsApiTests : IDisposable
{
    private readonly string _uploads = Path.Combine(Path.GetTempPath(), "cg-forms-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { if (Directory.Exists(_uploads)) Directory.Delete(_uploads, true); }

    private WebApplicationFactory<Program> Create(params (string Key, string Value)[] settings) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.UseSetting("Database:InMemory", "true");
            b.UseSetting("Database:InMemoryName", Guid.NewGuid().ToString());
            b.UseSetting("Images:UploadPath", _uploads);
            foreach (var (k, v) in settings) b.UseSetting(k, v);
        });

    private static HttpClient Client(WebApplicationFactory<Program> f)
    {
        var c = f.CreateClient();
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 Chrome/120");
        return c;
    }

    private static async Task<JsonElement> Body(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private static byte[] Png()
    {
        using var bmp = new SKBitmap(64, 48);
        bmp.Erase(SKColors.Teal);
        using var img = SKImage.FromBitmap(bmp);
        return img.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    private static async Task<Place> SeedPublishedPlaceAsync(WebApplicationFactory<Program> f)
    {
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;
        var p = new Place
        {
            Name = "صيدلية النور", Phone = "01011112222", CategoryId = db.Categories.First(c => c.Slug == "health").Id,
            AreaId = db.Areas.First().Id, Status = ListingStatus.Published, CreatedAt = now, UpdatedAt = now,
        };
        db.Places.Add(p);
        await db.SaveChangesAsync();
        return p;
    }

    private static MultipartFormDataContent PlaceForm(WebApplicationFactory<Program> f, Action<MultipartFormDataContent>? more = null)
    {
        using var scope = f.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var form = new MultipartFormDataContent
        {
            { new StringContent("صيدلية الشفاء"), "name" },
            { new StringContent(db.Categories.First(c => c.Slug == "health").Id.ToString()), "categoryId" },
            { new StringContent(db.Areas.First().Id.ToString()), "areaId" },
            { new StringContent("01012345678"), "phone" },
            { new StringContent("08:00"), "opensAt" },
            { new StringContent("22:00"), "closesAt" },
        };
        more?.Invoke(form);
        return form;
    }

    // ---------- reports ----------

    [Fact]
    public async Task Reporting_a_place_saves_a_report_and_a_removal_request_is_marked()
    {
        await using var f = Create();
        var place = await SeedPublishedPlaceAsync(f);
        var c = Client(f);

        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync($"/api/v1/places/{place.Id}/report", new { message = "الرقم مش شغال" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync($"/api/v1/places/{place.Id}/report", new { message = "", removal = true })).StatusCode);

        using var scope = f.Services.CreateScope();
        var reports = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Reports.OrderBy(r => r.Id).ToListAsync();
        Assert.Equal(2, reports.Count);
        Assert.False(reports[0].IsRemovalRequest);
        Assert.True(reports[1].IsRemovalRequest);
    }

    [Fact]
    public async Task A_report_needs_text_unless_it_is_a_removal_and_the_place_must_exist()
    {
        await using var f = Create();
        var place = await SeedPublishedPlaceAsync(f);
        var c = Client(f);
        var empty = await c.PostAsJsonAsync($"/api/v1/places/{place.Id}/report", new { message = "  " });
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.False(string.IsNullOrEmpty((await Body(empty)).GetProperty("error").GetString()));
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsJsonAsync("/api/v1/places/9999/report", new { message = "x" })).StatusCode);
    }

    [Fact]
    public async Task Reporting_with_the_spam_check_on_needs_a_token()
    {
        await using var f = Create(("Turnstile:SiteKey", "site"), ("Turnstile:SecretKey", "secret"));
        var place = await SeedPublishedPlaceAsync(f);
        var r = await Client(f).PostAsJsonAsync($"/api/v1/places/{place.Id}/report", new { message = "الرقم غلط" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    // ---------- add place ----------

    [Fact]
    public async Task Adding_a_place_saves_it_pending()
    {
        await using var f = Create();
        var r = await Client(f).PostAsync("/api/v1/places", PlaceForm(f));
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);

        using var scope = f.Services.CreateScope();
        var saved = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Places.SingleAsync(p => p.Name == "صيدلية الشفاء");
        Assert.Equal(ListingStatus.Pending, saved.Status);
        Assert.Equal(new TimeOnly(8, 0), saved.OpensAt);
    }

    [Fact]
    public async Task Adding_a_place_reports_each_wrong_field()
    {
        await using var f = Create();
        var c = Client(f);
        var r = await c.PostAsync("/api/v1/places", new MultipartFormDataContent { { new StringContent(""), "name" } });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        var fields = (await Body(r)).GetProperty("fields");
        Assert.True(fields.TryGetProperty("name", out _));
        Assert.True(fields.TryGetProperty("categoryId", out _));
        Assert.True(fields.TryGetProperty("areaId", out _));
        Assert.True(fields.TryGetProperty("phone", out _));

        // With the required fields filled, the phone number itself is checked.
        var bad = await c.PostAsync("/api/v1/places", PlaceForm(f, m => m.Add(new StringContent("0123"), "whatsApp")));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.True((await Body(bad)).GetProperty("fields").TryGetProperty("whatsApp", out _));

        using var scope = f.Services.CreateScope();
        Assert.DoesNotContain(scope.ServiceProvider.GetRequiredService<AppDbContext>().Places, p => p.Name == "صيدلية الشفاء");
    }

    [Fact]
    public async Task A_correction_points_at_the_place_it_corrects_and_the_place_must_exist()
    {
        await using var f = Create();
        var place = await SeedPublishedPlaceAsync(f);
        var c = Client(f);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync("/api/v1/places", PlaceForm(f, m => m.Add(new StringContent(place.Id.ToString()), "editOf")))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsync("/api/v1/places", PlaceForm(f, m => m.Add(new StringContent("9999"), "editOf")))).StatusCode);

        using var scope = f.Services.CreateScope();
        Assert.Equal(place.Id, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Places
            .Where(p => p.Status == ListingStatus.Pending).Select(p => p.EditOfPlaceId).SingleAsync());
    }

    [Fact]
    public async Task Place_photos_are_ignored_while_the_images_feature_is_off_and_saved_when_on()
    {
        await using var f = Create();
        Task<HttpStatusCode> Post() => Task.Run(async () =>
        {
            var form = PlaceForm(f, m => m.Add(new ByteArrayContent(Png()) { Headers = { ContentType = new("image/png") } }, "images", "a.png"));
            return (await Client(f).PostAsync("/api/v1/places", form)).StatusCode;
        });

        Assert.Equal(HttpStatusCode.NoContent, await Post());
        using (var scope = f.Services.CreateScope())
            Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<AppDbContext>().PlaceImages.CountAsync());

        using (var scope = f.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<FeatureService>().SetAsync(Features.Images, true);
        Assert.Equal(HttpStatusCode.NoContent, await Post());
        using (var scope = f.Services.CreateScope())
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<AppDbContext>().PlaceImages.CountAsync());
    }

    [Fact]
    public async Task The_form_options_list_categories_with_children_and_areas()
    {
        await using var f = Create();
        var o = await Body(await Client(f).GetAsync("/api/v1/forms/place"));
        Assert.True(o.GetProperty("categories").GetArrayLength() > 5);
        Assert.True(o.GetProperty("areas").GetArrayLength() > 0);
        Assert.False(o.GetProperty("imagesEnabled").GetBoolean());
    }

    // ---------- add property ----------

    private static async Task EnablePropertiesAsync(WebApplicationFactory<Program> f)
    {
        using var scope = f.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<FeatureService>().SetAsync(Features.Properties, true);
    }

    private static MultipartFormDataContent PropertyForm(WebApplicationFactory<Program> f, bool withImage = true, string phone = "01012345678")
    {
        using var scope = f.Services.CreateScope();
        var form = new MultipartFormDataContent
        {
            { new StringContent("Sale"), "purpose" },
            { new StringContent("Apartment"), "type" },
            { new StringContent("1450000"), "price" },
            { new StringContent("140"), "size" },
            { new StringContent(scope.ServiceProvider.GetRequiredService<AppDbContext>().Areas.First().Id.ToString()), "areaId" },
            { new StringContent("3"), "rooms" },
            { new StringContent("أحمد"), "advertiserName" },
            { new StringContent(phone), "advertiserPhone" },
            { new StringContent("Owner"), "advertiserType" },
        };
        if (withImage)
            form.Add(new ByteArrayContent(Png()) { Headers = { ContentType = new("image/png") } }, "images", "a.png");
        return form;
    }

    [Fact]
    public async Task Adding_a_property_saves_it_pending_with_its_photo()
    {
        await using var f = Create();
        await EnablePropertiesAsync(f);
        var r = await Client(f).PostAsync("/api/v1/properties", PropertyForm(f));
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);

        using var scope = f.Services.CreateScope();
        var saved = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Properties.Include(p => p.Images).SingleAsync();
        Assert.Equal(ListingStatus.Pending, saved.Status);
        Assert.Single(saved.Images);
        Assert.Equal(1_450_000m, saved.Price);
    }

    [Theory]
    [InlineData("Offer", true)]
    [InlineData("Wanted", false)]
    public async Task A_property_without_a_name_or_phone_is_refused_for_offers_and_wanted_alike(string kind, bool withPhoto)
    {
        await using var f = Create();
        await EnablePropertiesAsync(f);
        var c = Client(f);

        // Empty or blank name, missing phone: refused, with the field named, and nothing saved.
        foreach (var (name, phone, field) in new[] { ("", "01012345678", "advertiserName"), ("   ", "01012345678", "advertiserName"), ("أحمد", "", "advertiserPhone") })
        {
            var r = await c.PostAsync("/api/v1/properties", WithName(f, kind, withPhoto, name, phone));
            Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
            Assert.True((await Body(r)).GetProperty("fields").TryGetProperty(field, out _), field);
        }

        using var scope = f.Services.CreateScope();
        Assert.Empty(scope.ServiceProvider.GetRequiredService<AppDbContext>().Properties);
    }

    private static MultipartFormDataContent WithName(WebApplicationFactory<Program> f, string kind, bool withPhoto, string name, string phone)
    {
        using var scope = f.Services.CreateScope();
        var form = new MultipartFormDataContent
        {
            { new StringContent(kind), "kind" },
            { new StringContent("Sale"), "purpose" },
            { new StringContent("Apartment"), "type" },
            { new StringContent("1450000"), "price" },
            { new StringContent("140"), "size" },
            { new StringContent(scope.ServiceProvider.GetRequiredService<AppDbContext>().Areas.First().Id.ToString()), "areaId" },
            { new StringContent(name), "advertiserName" },
            { new StringContent(phone), "advertiserPhone" },
            { new StringContent("Owner"), "advertiserType" },
        };
        if (withPhoto)
            form.Add(new ByteArrayContent(Png()) { Headers = { ContentType = new("image/png") } }, "images", "a.png");
        return form;
    }

    [Fact]
    public async Task A_photo_is_optional_for_offers_and_for_wanted_listings()
    {
        await using var f = Create();
        await EnablePropertiesAsync(f);
        var c = Client(f);

        var wanted = PropertyForm(f, withImage: false);
        wanted.Add(new StringContent("Wanted"), "kind");
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync("/api/v1/properties", wanted)).StatusCode);

        var offerWithoutPhoto = PropertyForm(f, withImage: false);
        offerWithoutPhoto.Add(new StringContent("Offer"), "kind");
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync("/api/v1/properties", offerWithoutPhoto)).StatusCode);

        // A form that sends no kind at all (an old page) is an offer, and may skip the photo too.
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync("/api/v1/properties", PropertyForm(f, withImage: false))).StatusCode);

        using var scope = f.Services.CreateScope();
        var saved = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Properties.Include(p => p.Images).OrderBy(p => p.Id).ToListAsync();
        Assert.Equal(3, saved.Count);
        Assert.Equal(new[] { ListingKind.Wanted, ListingKind.Offer, ListingKind.Offer }, saved.Select(p => p.Kind));
        Assert.All(saved, p => { Assert.Equal(ListingStatus.Pending, p.Status); Assert.Empty(p.Images); });
    }

    [Fact]
    public async Task A_property_with_a_bad_phone_is_refused_and_nothing_is_saved()
    {
        await using var f = Create();
        await EnablePropertiesAsync(f);
        var c = Client(f);

        var badPhone = await c.PostAsync("/api/v1/properties", PropertyForm(f, phone: "0123"));
        Assert.Equal(HttpStatusCode.BadRequest, badPhone.StatusCode);
        Assert.True((await Body(badPhone)).GetProperty("fields").TryGetProperty("advertiserPhone", out _));

        using var scope = f.Services.CreateScope();
        Assert.Empty(scope.ServiceProvider.GetRequiredService<AppDbContext>().Properties);
    }

    [Fact]
    public async Task Photos_are_limited_to_5_MB_each_and_the_forms_announce_the_limit()
    {
        await using var f = Create();
        await EnablePropertiesAsync(f);
        var c = Client(f);

        Assert.Equal(5, (await Body(await c.GetAsync("/api/v1/forms/property"))).GetProperty("maxImageMegabytes").GetInt32());
        Assert.Equal(5, (await Body(await c.GetAsync("/api/v1/forms/place"))).GetProperty("maxImageMegabytes").GetInt32());

        // A 6 MB file is refused for its size (before it is even decoded)...
        var tooBig = PropertyForm(f, withImage: false);
        tooBig.Add(new ByteArrayContent(new byte[6 * 1024 * 1024]) { Headers = { ContentType = new("image/jpeg") } }, "images", "big.jpg");
        var r = await c.PostAsync("/api/v1/properties", tooBig);
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Contains("5", (await Body(r)).GetProperty("fields").GetProperty("images").GetString());

        // ...and an ordinary photo is fine.
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsync("/api/v1/properties", PropertyForm(f))).StatusCode);
        using var scope = f.Services.CreateScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Properties.CountAsync());
    }

    [Fact]
    public async Task A_file_that_is_not_an_image_is_refused()
    {
        await using var f = Create();
        await EnablePropertiesAsync(f);
        var form = PropertyForm(f, withImage: false);
        form.Add(new ByteArrayContent("not an image"u8.ToArray()) { Headers = { ContentType = new("image/png") } }, "images", "a.png");
        var r = await Client(f).PostAsync("/api/v1/properties", form);
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.True((await Body(r)).GetProperty("fields").TryGetProperty("images", out _));
    }

    [Fact]
    public async Task Property_forms_are_404_while_the_feature_is_off()
    {
        await using var f = Create();
        var c = Client(f);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsync("/api/v1/properties", PropertyForm(f))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/v1/forms/property")).StatusCode);
    }

    [Fact]
    public async Task Reporting_a_property_saves_a_report()
    {
        await using var f = Create();
        await EnablePropertiesAsync(f);
        int id;
        using (var scope = f.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = DateTime.UtcNow;
            var p = new Property
            {
                Purpose = ListingPurpose.Sale, Type = PropertyType.Apartment, Price = 1_000_000, Size = 100, AreaId = db.Areas.First().Id,
                AdvertiserName = "أحمد", AdvertiserPhone = "01012345678", AdvertiserType = AdvertiserType.Owner,
                Status = ListingStatus.Published, CreatedAt = now, UpdatedAt = now, PublishedAt = now, ExpiresAt = now.AddDays(30),
            };
            db.Properties.Add(p);
            await db.SaveChangesAsync();
            id = p.Id;
        }
        var r = await Client(f).PostAsJsonAsync($"/api/v1/properties/{id}/report", new { message = "العقار اتباع" });
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        using var check = f.Services.CreateScope();
        Assert.Equal(id, await check.ServiceProvider.GetRequiredService<AppDbContext>().Reports.Select(x => x.PropertyId).SingleAsync());
    }
}
