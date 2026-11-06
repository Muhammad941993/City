using System.Net;
using System.Text.RegularExpressions;
using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CityGuide.Tests;

/// <summary>"Remove my number" requests and the admin action log.</summary>
public class TrustTests : IDisposable
{
    private const string Browser = "Mozilla/5.0 (Windows NT 10.0; Win64) Chrome/120 Safari/537.36";
    private const string Email = "admin@local.test";       // dev seed values from appsettings.Development.json
    private const string Password = "ChangeMe-2026";

    private readonly AppDbContext _db;
    private readonly string _uploads = Path.Combine(Path.GetTempPath(), "cg-trust-" + Guid.NewGuid().ToString("N"));

    public TrustTests()
    {
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        Seeder.SeedTaxonomyAsync(_db).GetAwaiter().GetResult();
    }

    public void Dispose() => _db.Dispose();

    private Moderation NewModeration(AdminLog? log = null) => new(_db,
        new ImageStore(Options.Create(new ImageOptions { UploadPath = _uploads }), new TrustEnv()),
        new CityClock(Options.Create(new SiteOptions())), log ?? TestLog.Create(_db));

    private Place AddPlace(string name = "صيدلية الشفاء", ListingStatus status = ListingStatus.Pending)
    {
        var p = new Place
        {
            Name = name, Phone = "01012345678", CategoryId = _db.Categories.First(c => c.ParentId != null).Id,
            AreaId = _db.Areas.First().Id, Status = status, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
        };
        _db.Places.Add(p);
        _db.SaveChanges();
        return p;
    }

    // ---- report marker -------------------------------------------------------------------

    [Fact]
    public void Removal_requests_are_recognised_by_their_marker_and_read_cleanly()
    {
        var r = new Report { Message = Report.RemovalPrefix + "الرقم ده بتاعي" };
        Assert.True(r.IsRemovalRequest);
        Assert.Equal("الرقم ده بتاعي", r.DisplayMessage);

        var plain = new Report { Message = "المحل نقل" };
        Assert.False(plain.IsRemovalRequest);
        Assert.Equal("المحل نقل", plain.DisplayMessage);
    }

    // ---- log writing ---------------------------------------------------------------------

    [Fact]
    public async Task Moderation_actions_are_logged_with_names_that_survive_a_delete()
    {
        var m = NewModeration();
        var p = AddPlace("صيدلية الشفاء");

        await m.ApprovePlaceAsync(p.Id);
        await m.RejectPlaceAsync(p.Id, " رقم غلط ");
        await m.DeletePlaceAsync(p.Id);

        var log = await _db.AdminLog.OrderBy(l => l.Id).ToListAsync();
        Assert.Equal(["place.approve", "place.reject", "place.delete"], log.Select(l => l.Action));
        Assert.All(log, l =>
        {
            Assert.Equal("Place", l.TargetType);
            Assert.Equal(p.Id, l.TargetId);
            Assert.Equal("system", l.Admin);
            Assert.Contains("صيدلية الشفاء", l.Summary);
        });
        Assert.Contains("رقم غلط", log[1].Summary);
        Assert.Empty(_db.Places.Where(x => x.Id == p.Id)); // the place is gone, its log line is not
    }

    [Fact]
    public async Task Property_actions_are_logged()
    {
        var prop = new Property
        {
            AreaId = _db.Areas.First().Id, AdvertiserName = "x", AdvertiserPhone = "01012345678", Type = PropertyType.Apartment,
            Price = 1, Size = 100, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
        };
        _db.Properties.Add(prop);
        _db.SaveChanges();

        var m = NewModeration();
        await m.ApprovePropertyAsync(prop.Id);
        await m.ClosePropertyAsync(prop.Id);
        await m.RejectPropertyAsync(prop.Id, null);
        await m.DeletePropertyAsync(prop.Id);

        Assert.Equal(["property.approve", "property.close", "property.reject", "property.delete"],
            (await _db.AdminLog.OrderBy(l => l.Id).ToListAsync()).Select(l => l.Action));
    }

    [Fact]
    public async Task A_correction_suggestion_that_is_approved_or_rejected_is_logged_against_the_original()
    {
        var original = AddPlace("الأصل", ListingStatus.Published);
        var s1 = AddPlace("اقتراح 1"); s1.EditOfPlaceId = original.Id;
        var s2 = AddPlace("اقتراح 2"); s2.EditOfPlaceId = original.Id;
        _db.SaveChanges();

        var m = NewModeration();
        await m.ApprovePlaceAsync(s1.Id);
        await m.RejectPlaceAsync(s2.Id, null);

        var log = await _db.AdminLog.OrderBy(l => l.Id).ToListAsync();
        Assert.Equal(["place.approve_edit", "place.reject"], log.Select(l => l.Action));
        Assert.All(log, l => Assert.Equal(original.Id, l.TargetId));
    }

    [Fact]
    public async Task Long_summaries_are_cut_to_the_column_size()
    {
        await TestLog.Create(_db).WriteAsync("place.edit", "Place", 1, new string('م', 1000));
        Assert.Equal(AdminLog.SummaryMax, (await _db.AdminLog.SingleAsync()).Summary.Length);
    }

    [Fact]
    public async Task A_broken_log_never_breaks_the_admin_action()
    {
        // The log gets its own database context, which is already disposed, so every write throws.
        var dead = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        dead.Dispose();
        var brokenLog = new AdminLog(dead, new HttpContextAccessor(), new CityClock(Options.Create(new SiteOptions())), NullLogger<AdminLog>.Instance);

        var p = AddPlace();
        Assert.Equal(p.Id, await NewModeration(brokenLog).ApprovePlaceAsync(p.Id));
        Assert.Equal(ListingStatus.Published, (await _db.Places.AsNoTracking().FirstAsync(x => x.Id == p.Id)).Status);
    }

    [Fact]
    public void Every_label_has_text_and_unknown_keys_fall_back_to_the_key()
    {
        Assert.All(AdminLog.Labels, kv => Assert.False(string.IsNullOrWhiteSpace(kv.Value)));
        Assert.Equal("something.new", AdminLog.Label("something.new"));
        Assert.Equal("/admin/places/edit/4", AdminLog.TargetUrl(new AdminLogEntry { TargetType = "Place", TargetId = 4 }));
        Assert.Null(AdminLog.TargetUrl(new AdminLogEntry { TargetType = "Import" }));
    }

    // ---- through the real app ------------------------------------------------------------

    private static WebApplicationFactory<Program> Create() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.UseSetting("Database:InMemory", "true");
            b.UseSetting("Database:InMemoryName", Guid.NewGuid().ToString());
            b.UseSetting("RateLimits:SubmitPerHour", "200");
            b.UseSetting("RateLimits:LoginPer10Minutes", "200");
            b.UseSetting("RateLimits:GlobalPerMinute", "1000");
        });

    private static HttpClient NewBrowser(WebApplicationFactory<Program> f)
    {
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", Browser);
        return c;
    }

    private static async Task<HttpResponseMessage> Post(HttpClient c, string pageUrl, string postUrl, params (string, string)[] fields)
    {
        var html = await c.GetStringAsync(pageUrl);
        var token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        var form = fields.Select(f => new KeyValuePair<string, string>(f.Item1, f.Item2)).Append(new("__RequestVerificationToken", token));
        return await c.PostAsync(postUrl, new FormUrlEncodedContent(form));
    }

    private static async Task<HttpClient> AdminAsync(WebApplicationFactory<Program> f)
    {
        var c = NewBrowser(f);
        var r = await Post(c, "/admin/login", "/admin/login", ("email", Email), ("password", Password));
        Assert.Equal("/admin", r.Headers.Location!.OriginalString);
        return c;
    }

    private static List<Report> Reports(WebApplicationFactory<Program> f)
    {
        using var scope = f.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<AppDbContext>().Reports.AsNoTracking().OrderBy(r => r.Id).ToList();
    }

    [Fact]
    public async Task A_removal_request_needs_no_text_and_an_empty_plain_report_is_refused()
    {
        await using var f = Create();
        var c = NewBrowser(f);

        var empty = await Post(c, "/places/3", "/places/3?handler=Report", ("message", ""), ("kind", "report"));
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);   // page re-shown, nothing saved
        Assert.Empty(Reports(f));

        var removal = await Post(c, "/places/3", "/places/3?handler=Report", ("message", ""), ("kind", "remove"));
        Assert.Equal(HttpStatusCode.Redirect, removal.StatusCode);
        Assert.Contains("removal=True", removal.Headers.Location!.ToString());
        var report = Assert.Single(Reports(f));
        Assert.True(report.IsRemovalRequest);
        Assert.Equal(3, report.PlaceId);

        var thanks = await c.GetStringAsync(removal.Headers.Location!.ToString());
        Assert.Contains("طلب حذف الرقم", thanks);
    }

    [Fact]
    public async Task Removal_text_is_kept_and_the_marker_cannot_be_forged_by_a_plain_report()
    {
        await using var f = Create();
        var c = NewBrowser(f);

        await Post(c, "/places/3", "/places/3?handler=Report", ("message", "الرقم ده بتاعي وأنا مش عايزه"), ("kind", "remove"));
        await Post(c, "/places/3", "/places/3?handler=Report", ("message", "المحل نقل"), ("kind", "report"));
        await Post(c, "/places/3", "/places/3?handler=Report", ("message", "المحل نقل تاني"));        // an old form without "kind"

        var reports = Reports(f);
        Assert.Equal(3, reports.Count);
        Assert.Equal("الرقم ده بتاعي وأنا مش عايزه", reports[0].DisplayMessage);
        Assert.False(reports[1].IsRemovalRequest);
        Assert.False(reports[2].IsRemovalRequest);
    }

    [Fact]
    public async Task Policy_and_place_pages_explain_how_to_remove_a_number()
    {
        await using var f = Create();
        var c = NewBrowser(f);
        Assert.Contains("طلب حذف الرقم", await c.GetStringAsync("/policy"));
        var place = await c.GetStringAsync("/places/3");
        Assert.Contains("طلب حذف الرقم", place);
        Assert.Contains("name=\"kind\" value=\"remove\"", place);
        Assert.Contains("بنراجع الطلبات دي الأول", await c.GetStringAsync("/policy"));
    }

    [Fact]
    public async Task Removal_requests_come_first_in_the_queue_and_one_click_hides_the_place_and_logs_it()
    {
        await using var f = Create();
        var visitor = NewBrowser(f);
        await Post(visitor, "/places/2", "/places/2?handler=Report", ("message", "رقم غلط"), ("kind", "report"));      // older, plain
        await Post(visitor, "/places/3", "/places/3?handler=Report", ("message", ""), ("kind", "remove"));              // newer, removal

        var admin = await AdminAsync(f);
        var queue = await admin.GetStringAsync("/admin");
        var removalAt = queue.IndexOf("طلب حذف رقم", StringComparison.Ordinal);
        var plainAt = queue.IndexOf("رقم غلط", StringComparison.Ordinal);
        Assert.True(removalAt > 0 && plainAt > removalAt, "the removal request must be listed before the plain report");

        var removalId = Reports(f).Single(r => r.IsRemovalRequest).Id;
        Assert.Contains("إخفاء المكان وإغلاق الطلب", queue); // the one-click button is offered for removal requests

        var hide = await Post(admin, "/admin", $"/admin?handler=HidePlace&id={removalId}");
        Assert.Equal(HttpStatusCode.Redirect, hide.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync("/places/3")).StatusCode);          // hidden from the public
        Assert.True(Reports(f).Single(r => r.PlaceId == 3).IsResolved);
        Assert.False(Reports(f).Single(r => r.PlaceId == 2).IsResolved);                                    // other places untouched

        var log = await admin.GetStringAsync("/admin/log");
        Assert.Contains("إخفاء مكان بطلب حذف الرقم", log);
        Assert.Contains("رفض / إخفاء مكان", log);   // the underlying rejection is logged too
        Assert.Contains("admin@local.test", log);    // and attributed to the signed-in admin
    }

    [Fact]
    public async Task Log_page_is_admin_only_lists_newest_first_filters_and_pages()
    {
        await using var f = Create();
        Assert.Equal(HttpStatusCode.Redirect, (await NewBrowser(f).GetAsync("/admin/log")).StatusCode);

        using (var scope = f.Services.CreateScope())
        {
            var log = scope.ServiceProvider.GetRequiredService<AdminLog>();
            for (var i = 1; i <= 60; i++) await log.WriteAsync(i % 2 == 0 ? "place.edit" : "place.create", "Place", i, $"سطر-{i:D3}");
        }

        var admin = await AdminAsync(f);
        var page1 = await admin.GetStringAsync("/admin/log");
        Assert.Contains("سطر-060", page1);
        Assert.DoesNotContain("سطر-005", page1);                       // beyond the first 50
        Assert.True(page1.IndexOf("سطر-060", StringComparison.Ordinal) < page1.IndexOf("سطر-059", StringComparison.Ordinal));

        var page2 = await admin.GetStringAsync("/admin/log?p=2");
        Assert.Contains("سطر-005", page2);
        Assert.DoesNotContain("سطر-060", page2);

        var edits = await admin.GetStringAsync("/admin/log?action=place.edit");
        Assert.Contains("سطر-060", edits);
        Assert.DoesNotContain("سطر-059", edits);                       // odd numbers are place.create
    }

    [Fact]
    public async Task Saving_a_place_in_the_admin_writes_a_log_line_with_the_admins_name()
    {
        await using var f = Create();
        var admin = await AdminAsync(f);
        var verify = await Post(admin, "/admin/places/edit/3", "/admin/places/edit/3?handler=ToggleVerified");
        Assert.Equal(HttpStatusCode.Redirect, verify.StatusCode);

        var log = await admin.GetStringAsync("/admin/log");
        Assert.Contains("تغيير علامة التوثيق", log);
        Assert.Contains("admin@local.test", log);
    }

    private sealed class TrustEnv : Microsoft.AspNetCore.Hosting.IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = Path.GetTempPath();
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
        public string ApplicationName { get; set; } = "tests";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public string EnvironmentName { get; set; } = "Test";
    }
}
