using System.Net;
using System.Text;
using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace CityGuide.Tests;

public class PlaceImportTests : IDisposable
{
    private const string Header = "name,category,sub-category,area,phone,whatsapp,address,description,24 hours,opens,closes,verified";

    private readonly AppDbContext _db;
    private readonly PlaceImport _import;
    private readonly string _cat, _sub, _area;

    public PlaceImportTests()
    {
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        Seeder.SeedTaxonomyAsync(_db).GetAwaiter().GetResult();
        _import = new PlaceImport(_db, new CityClock(Options.Create(new SiteOptions())),
            new ImageStore(Options.Create(new ImageOptions { UploadPath = Path.GetTempPath() }), new Env()), TestLog.Create(_db));

        var parent = _db.Categories.Include(c => c.Children).First(c => c.ParentId == null && c.Children.Count > 0);
        _cat = parent.Name;
        _sub = parent.Children.First().Name;
        _area = _db.Areas.OrderBy(a => a.SortOrder).First().Name;
    }

    public void Dispose() => _db.Dispose();

    private static byte[] Bytes(string text, bool bom = false) =>
        (bom ? new byte[] { 0xEF, 0xBB, 0xBF } : []).Concat(Encoding.UTF8.GetBytes(text)).ToArray();

    private string Row(string name = "مطعم النيل", string? cat = null, string sub = "", string? area = null, string phone = "01012345678",
        string whatsapp = "", string address = "", string desc = "", string all = "no", string opens = "", string closes = "", string verified = "no") =>
        string.Join(',', name, cat ?? _cat, sub, area ?? _area, phone, whatsapp, address, desc, all, opens, closes, verified);

    private Task<ImportPreview> Analyze(params string[] rows) =>
        _import.AnalyzeAsync(Bytes(Header + "\r\n" + string.Join("\r\n", rows)));

    // ---- parsing -------------------------------------------------------------------------

    [Fact]
    public async Task Bom_is_ignored()
    {
        var p = await _import.AnalyzeAsync(Bytes(Header + "\r\n" + Row(), bom: true));
        Assert.Null(p.FileError);
        Assert.Single(p.Valid);
    }

    [Theory]
    [InlineData(';')]
    [InlineData('\t')]
    public async Task Semicolon_and_tab_delimiters_are_detected(char d)
    {
        var text = (Header + "\r\n" + Row()).Replace(',', d);
        var p = await _import.AnalyzeAsync(Bytes(text));
        Assert.Null(p.FileError);
        Assert.Equal("مطعم النيل", Assert.Single(p.Valid).Name);
    }

    [Fact]
    public async Task Quoted_commas_and_line_breaks_stay_in_one_field()
    {
        var p = await Analyze(Row(address: "\"شارع الجمهورية، بجوار البنك\r\nالدور الثاني\""));
        var v = Assert.Single(p.Valid);
        Assert.Equal("شارع الجمهورية، بجوار البنك\nالدور الثاني", v.Address); // the line break stays (CR LF is stored as LF)
    }

    [Fact]
    public async Task Blank_lines_are_skipped_and_missing_columns_are_reported()
    {
        var p = await Analyze(Row(), ",,,,,,,,,,,", "");
        Assert.Single(p.Valid);
        Assert.Empty(p.Errors);

        var bad = await _import.AnalyzeAsync(Bytes("name,phone\r\nx,0101"));
        Assert.NotNull(bad.FileError);
        Assert.NotNull((await _import.AnalyzeAsync([])).FileError);
    }

    [Fact]
    public async Task More_than_2000_rows_is_refused()
    {
        var rows = Enumerable.Range(0, PlaceImport.MaxRows + 1).Select(i => Row(name: "م" + i, phone: "010" + (10000000 + i)));
        var p = await Analyze(rows.ToArray());
        Assert.NotNull(p.FileError);
        Assert.Empty(p.Valid);
    }

    [Fact]
    public async Task The_downloadable_template_is_itself_valid()
    {
        // The example row uses a made-up category, so only the structure is checked here.
        var p = await _import.AnalyzeAsync(PlaceImport.Template());
        Assert.Null(p.FileError);
        Assert.Equal(1, p.TotalRows);
    }

    // ---- matching and rules --------------------------------------------------------------

    [Theory]
    [InlineData("  أحمد  ", "احمد")]
    [InlineData("إبراهيم", "ابراهيم")]
    [InlineData("آمنة", "امنة")]
    [InlineData("مستشفى", "مستشفي")]
    [InlineData("مُحَمَّد", "محمد")]
    [InlineData("وسط  البلد", "وسطالبلد")]
    [InlineData("Cafe", "cafe")]
    public void Name_key_ignores_spacing_diacritics_and_letter_variants(string input, string expected) =>
        Assert.Equal(PlaceImport.NameKey(expected), PlaceImport.NameKey(input));

    [Fact]
    public async Task Category_and_area_match_despite_spelling_variants()
    {
        var p = await Analyze(Row(cat: "  " + _cat.Replace('ا', 'أ') + " ", sub: _sub, area: _area));
        var v = Assert.Single(p.Valid);
        // sub-category wins over the top-level category
        Assert.Equal(_sub, _db.Categories.Find(v.CategoryId)!.Name);
    }

    [Theory]
    [InlineData("", "التصنيف فاضي")]
    [InlineData("تصنيف غلط", "مش موجود")]
    public async Task Unknown_category_is_an_error_and_never_created(string cat, string reason)
    {
        var before = _db.Categories.Count();
        var p = await Analyze(Row(cat: cat));
        Assert.Empty(p.Valid);
        Assert.Contains(reason, Assert.Single(p.Errors).Reason);
        Assert.Equal(before, _db.Categories.Count());
    }

    [Fact]
    public async Task Each_bad_row_gets_its_own_reason()
    {
        var p = await Analyze(
            Row(name: ""),                              // 2: empty name
            Row(name: "ب", sub: "فرعي غلط"),             // 3: unknown sub-category
            Row(name: "ج", area: "منطقة غلط"),           // 4: unknown area
            Row(name: "د", phone: "12"),                 // 5: invalid phone
            Row(name: "هـ", whatsapp: "022345678"),      // 6: whatsapp must be mobile
            Row(name: "و", opens: "09:00"),              // 7: only one opening time
            Row(name: "ز", opens: "25:99", closes: "10:00"), // 8: bad time
            Row(name: "ح", all: "maybe"),                // 9: bad yes/no
            Row(name: new string('x', 151)),             // 10: name too long
            Row(name: "ط"));                             // 11: fine
        Assert.Equal(9, p.Errors.Count);
        Assert.Equal(Enumerable.Range(2, 9), p.Errors.Select(e => e.Line));
        Assert.All(p.Errors, e => Assert.False(string.IsNullOrWhiteSpace(e.Reason)));
        Assert.Equal("ط", Assert.Single(p.Valid).Name);
    }

    [Fact]
    public async Task Phones_are_normalized_and_landlines_are_allowed()
    {
        var p = await Analyze(
            Row(name: "أ", phone: "+20 101 234 5678", whatsapp: "٠١٠١٢٣٤٥٦٧٨"),
            Row(name: "ب", phone: "0482345678"));
        Assert.Equal("01012345678", p.Valid[0].Phone);
        Assert.Equal("01012345678", p.Valid[0].WhatsApp);
        Assert.Equal("0482345678", p.Valid[1].Phone);
    }

    [Fact]
    public async Task Hours_and_flags_are_read()
    {
        var p = await Analyze(
            Row(name: "أ", all: "yes", verified: "نعم"),
            Row(name: "ب", opens: "٩:00", closes: "23:30"));
        Assert.True(p.Valid[0].Is24Hours);
        Assert.True(p.Valid[0].Verified);
        Assert.Equal(new TimeOnly(9, 0), p.Valid[1].OpensAt);
        Assert.Equal(new TimeOnly(23, 30), p.Valid[1].ClosesAt);
    }

    // ---- duplicates ----------------------------------------------------------------------

    [Fact]
    public async Task Same_phone_and_name_is_a_duplicate_inside_the_file()
    {
        var p = await Analyze(Row(name: "مطعم النيل"), Row(name: "  مطعم  النيل "));
        Assert.Single(p.Valid);
        Assert.Single(p.Duplicates);
        Assert.Equal(3, p.Duplicates[0].Line);
    }

    [Fact]
    public async Task Same_phone_and_name_is_a_duplicate_of_a_place_already_on_the_site()
    {
        await _import.ImportAsync(Bytes(Header + "\r\n" + Row()));
        var p = await Analyze(Row());
        Assert.Empty(p.Valid);
        Assert.Single(p.Duplicates);
    }

    [Fact]
    public async Task Same_phone_with_a_different_name_is_only_a_warning()
    {
        var p = await Analyze(Row(name: "مطعم النيل"), Row(name: "كافيه النيل"));
        Assert.Equal(2, p.Valid.Count);
        Assert.Empty(p.Duplicates);
        Assert.Equal(3, Assert.Single(p.Warnings).Line);
    }

    // ---- saving and undo -----------------------------------------------------------------

    [Fact]
    public async Task Import_saves_only_valid_rows_published_and_unverified_by_default()
    {
        var before = _db.Places.Count();
        var r = (await _import.ImportAsync(Bytes(Header + "\r\n" + string.Join("\r\n",
            Row(name: "أ"), Row(name: "ب", verified: "yes"), Row(name: "", phone: "01099999999")))))!;

        Assert.Equal(2, r.Added);
        Assert.Equal(1, r.Skipped);
        var added = await _db.Places.Where(p => p.ImportBatchId == r.BatchId).OrderBy(p => p.Id).ToListAsync();
        Assert.Equal(before + 2, _db.Places.Count());
        Assert.All(added, p => Assert.Equal(ListingStatus.Published, p.Status));
        Assert.False(added[0].IsVerified);
        Assert.True(added[1].IsVerified);
    }

    [Fact]
    public async Task A_broken_file_saves_nothing()
    {
        var before = _db.Places.Count();
        Assert.Null(await _import.ImportAsync(Bytes("name,phone\r\nx,0101")));
        Assert.Equal(before, _db.Places.Count());
    }

    [Fact]
    public async Task Undo_removes_only_that_batch()
    {
        var seeded = _db.Places.Count();
        var a = (await _import.ImportAsync(Bytes(Header + "\r\n" + Row(name: "أ") + "\r\n" + Row(name: "ب"))))!;
        var b = (await _import.ImportAsync(Bytes(Header + "\r\n" + Row(name: "ج", phone: "01055555555"))))!;

        Assert.Equal(2, (await _import.RecentBatchesAsync()).Single(x => x.BatchId == a.BatchId).Count);
        Assert.Equal(2, await _import.UndoAsync(a.BatchId));
        Assert.Equal(0, await _import.UndoAsync(a.BatchId)); // already gone
        Assert.Equal(seeded + 1, _db.Places.Count());
        Assert.Equal(b.BatchId, (await _import.RecentBatchesAsync()).Single().BatchId);
    }

    // ---- through the real app ------------------------------------------------------------

    [Fact]
    public async Task Import_pages_are_admin_only()
    {
        await using var f = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Development");
            b.UseSetting("Database:InMemory", "true");
            b.UseSetting("Database:InMemoryName", Guid.NewGuid().ToString());
        });
        var c = f.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64) Chrome/120 Safari/537.36");

        foreach (var url in new[] { "/admin/import", "/admin/import?handler=Template" })
        {
            var r = await c.GetAsync(url);
            Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
            Assert.Contains("/admin/login", r.Headers.Location!.ToString());
        }
    }

    private sealed class Env : IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ApplicationName { get; set; } = "tests";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public string EnvironmentName { get; set; } = "Test";
    }
}
