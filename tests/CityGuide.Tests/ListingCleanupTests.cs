using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CityGuide.Tests;

/// <summary>The cleanup job (decision 052): ended properties are deleted with their photos, or only marked expired.</summary>
public class ListingCleanupTests : IDisposable
{
    private readonly AppDbContext _db;
    private readonly Files _files = new();
    private static readonly DateTime Now = new(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);

    private sealed class Files : IImageFiles
    {
        public readonly HashSet<string> Stored = new();
        public bool FailDelete;
        public Task PutAsync(string fileName, byte[] data, CancellationToken ct = default) { Stored.Add(fileName); return Task.CompletedTask; }
        public bool Delete(string fileName) { if (FailDelete) return false; Stored.Remove(fileName); return true; }
    }

    private sealed class Env : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "t";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }

    public ListingCleanupTests()
    {
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        Seeder.SeedTaxonomyAsync(_db).GetAwaiter().GetResult();
    }

    public void Dispose() => _db.Dispose();

    private ListingCleanup Cleanup() => new(_db,
        new ImageStore(Options.Create(new ImageOptions()), new Env(), _files), TestLog.Create(_db), NullLogger<ListingCleanup>.Instance);

    private Property Add(ListingStatus status, DateTime? expiresAt, bool autoDelete = true, int photos = 2)
    {
        var p = new Property
        {
            AreaId = _db.Areas.First().Id, AdvertiserName = "x", AdvertiserPhone = "01012345678",
            CreatedAt = Now, UpdatedAt = Now, Status = status, ExpiresAt = expiresAt, AutoDelete = autoDelete,
        };
        for (var i = 0; i < photos; i++)
        {
            var name = Guid.NewGuid().ToString("N");
            p.Images.Add(new PropertyImage { FileName = name, SortOrder = i });
            _files.Stored.Add(name + ".webp");
            _files.Stored.Add(name + "_t.webp");
        }
        _db.Properties.Add(p);
        _db.SaveChanges();
        return p;
    }

    [Fact]
    public async Task An_ended_auto_delete_property_is_deleted_with_all_its_photos_and_logged()
    {
        var ended = Add(ListingStatus.Published, Now.AddMinutes(-1));
        var result = await Cleanup().RunAsync(Now);

        Assert.Equal(new CleanupResult(1, 0, 0), result);
        Assert.False(_db.Properties.Any(p => p.Id == ended.Id));
        Assert.Empty(_files.Stored);
        Assert.Empty(_db.PropertyImages);
        Assert.Contains(_db.AdminLog, e => e.Action == "property.auto_delete" && e.TargetId == null);
    }

    [Fact]
    public async Task Without_auto_delete_it_is_only_marked_expired_and_keeps_its_photos()
    {
        var p = Add(ListingStatus.Published, Now.AddHours(-3), autoDelete: false);
        var result = await Cleanup().RunAsync(Now);

        Assert.Equal(new CleanupResult(0, 1, 0), result);
        Assert.Equal(ListingStatus.Expired, _db.Properties.AsNoTracking().Single(x => x.Id == p.Id).Status);
        Assert.Equal(4, _files.Stored.Count);
    }

    [Fact]
    public async Task Properties_that_are_not_due_are_left_alone()
    {
        Add(ListingStatus.Published, Now.AddDays(2));       // still running
        Add(ListingStatus.Pending, null);                    // not published yet
        Add(ListingStatus.Pending, Now.AddDays(-9));         // never deleted while waiting for review
        Add(ListingStatus.Rejected, Now.AddDays(-9));
        var result = await Cleanup().RunAsync(Now);

        Assert.Equal(new CleanupResult(0, 0, 0), result);
        Assert.Equal(4, _db.Properties.Count());
        Assert.Equal(16, _files.Stored.Count);
    }

    [Fact]
    public async Task An_expired_property_switched_to_auto_delete_is_deleted_on_the_next_run()
    {
        var p = Add(ListingStatus.Expired, Now.AddDays(-3), autoDelete: true);
        Assert.Equal(new CleanupResult(1, 0, 0), await Cleanup().RunAsync(Now));
        Assert.False(_db.Properties.Any(x => x.Id == p.Id));
    }

    [Fact]
    public async Task When_a_photo_cannot_be_removed_the_property_stays_and_the_next_run_finishes_the_job()
    {
        var p = Add(ListingStatus.Published, Now.AddMinutes(-1));
        _files.FailDelete = true;
        Assert.Equal(new CleanupResult(0, 0, 1), await Cleanup().RunAsync(Now));
        Assert.True(_db.Properties.Any(x => x.Id == p.Id));
        Assert.Equal(4, _files.Stored.Count);

        _files.FailDelete = false;
        Assert.Equal(new CleanupResult(1, 0, 0), await Cleanup().RunAsync(Now.AddHours(12)));
        Assert.False(_db.Properties.Any(x => x.Id == p.Id));
        Assert.Empty(_files.Stored);
    }
}
