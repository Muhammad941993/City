using System.Text;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using SkiaSharp;

namespace CityGuide.Tests;

public class ImageStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "cg-img-" + Guid.NewGuid().ToString("N"));
    private readonly ImageStore _store;

    public ImageStoreTests()
    {
        _store = new ImageStore(Options.Create(new ImageOptions { UploadPath = _dir, FullWidth = 800, ThumbWidth = 200 }), new Env());
    }

    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    private static IFormFile File(byte[] bytes, string name = "a.png") =>
        new FormFile(new MemoryStream(bytes), 0, bytes.Length, "images", name);

    private static byte[] Png(int w, int h)
    {
        using var bmp = new SKBitmap(w, h);
        bmp.Erase(SKColors.Teal);
        using var img = SKImage.FromBitmap(bmp);
        return img.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    [Fact]
    public async Task Saves_resized_webp_and_thumbnail()
    {
        var (name, error) = await _store.SaveAsync(File(Png(1600, 1200)));
        Assert.Null(error);
        using var full = SKBitmap.Decode(Path.Combine(_dir, name + ".webp"));
        using var thumb = SKBitmap.Decode(Path.Combine(_dir, name + "_t.webp"));
        Assert.Equal((800, 600), (full.Width, full.Height));
        Assert.Equal((200, 150), (thumb.Width, thumb.Height));
    }

    [Fact]
    public async Task Small_images_are_not_upscaled()
    {
        var (name, _) = await _store.SaveAsync(File(Png(300, 100)));
        using var full = SKBitmap.Decode(Path.Combine(_dir, name + ".webp"));
        Assert.Equal(300, full.Width);
    }

    /// <summary>Big JPEGs are opened at a reduced size to save memory; the saved photo must not get smaller or change shape.</summary>
    [Theory]
    [InlineData(4000, 3000, 800, 600)]
    [InlineData(1000, 750, 800, 600)]
    [InlineData(900, 600, 800, 533)] // no reduced size is wide enough
    [InlineData(700, 500, 700, 500)]
    public async Task Big_jpeg_keeps_its_saved_size(int w, int h, int savedW, int savedH)
    {
        var (name, error) = await _store.SaveAsync(File(Jpeg(w, h), "a.jpg"));
        Assert.Null(error);
        using var full = SKBitmap.Decode(Path.Combine(_dir, name + ".webp"));
        Assert.Equal(savedW, full.Width);
        Assert.InRange(full.Height, savedH - 1, savedH + 1); // the reduced size is rounded to whole pixels
    }

    [Fact]
    public async Task Big_sideways_phone_photo_is_turned_upright()
    {
        // Left half red, right half blue, marked "turn 90 degrees clockwise": red must end up on top.
        var (name, error) = await _store.SaveAsync(File(Jpeg(4000, 3000, sideways: true), "a.jpg"));
        Assert.Null(error);
        using var full = SKBitmap.Decode(Path.Combine(_dir, name + ".webp"));
        Assert.Equal(800, full.Width);
        Assert.InRange(full.Height, 1066, 1067);
        Assert.True(full.GetPixel(400, 100) is { Red: > 200, Blue: < 60 });
        Assert.True(full.GetPixel(400, 960) is { Blue: > 200, Red: < 60 });
    }

    [Fact]
    public async Task Photos_sent_together_are_all_saved()
    {
        var photo = Jpeg(2000, 1500);
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => _store.SaveAsync(File(photo, "a.jpg")))));
        Assert.All(results, r => Assert.Null(r.Error));
        Assert.Equal(12, Directory.GetFiles(_dir).Length);

        // A refused file must not block the photos after it.
        Assert.NotNull((await _store.SaveAsync(File([1, 2, 3], "x.jpg"))).Error);
        Assert.Null((await _store.SaveAsync(File(photo, "a.jpg"))).Error);
    }

    private static byte[] Jpeg(int w, int h, bool sideways = false)
    {
        using var bmp = new SKBitmap(w, h);
        using (var canvas = new SKCanvas(bmp))
        using (var red = new SKPaint { Color = SKColors.Red })
        {
            canvas.Clear(SKColors.Blue);
            canvas.DrawRect(0, 0, w / 2f, h, red);
        }
        using var data = bmp.Encode(SKEncodedImageFormat.Jpeg, 90);
        var jpeg = data.ToArray();
        if (!sideways) return jpeg;
        byte[] exif =
        [
            0xFF, 0xE1, 0, 34, .. "Exif"u8, 0, 0, .. "MM"u8, 0, 42, 0, 0, 0, 8,
            0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 6, 0, 0, // orientation = 6
            0, 0, 0, 0
        ];
        return [.. jpeg[..2], .. exif, .. jpeg[2..]];
    }

    [Fact]
    public async Task Rejects_non_images()
    {
        var (name, error) = await _store.SaveAsync(File(Encoding.UTF8.GetBytes("<script>alert(1)</script>"), "x.jpg"));
        Assert.Null(name);
        Assert.NotNull(error);
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public void Delete_ignores_non_guid_names()
    {
        var outside = Path.Combine(_dir, "..", "keep.webp");
        System.IO.File.WriteAllText(outside, "x");
        _store.Delete("../keep");
        Assert.True(System.IO.File.Exists(outside));
        System.IO.File.Delete(outside);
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

/// <summary>The image store works the same on top of any <see cref="IImageFiles"/> (disk now, Cloudflare R2 next).</summary>
public class ImageStoreFilesTests
{
    private sealed class MemoryFiles : IImageFiles
    {
        public readonly Dictionary<string, byte[]> Stored = new();
        public bool FailDelete;
        public bool FailPut;

        public Task PutAsync(string fileName, byte[] data, CancellationToken ct = default)
        {
            if (FailPut) throw new IOException("down");
            Stored[fileName] = data;
            return Task.CompletedTask;
        }

        public bool Delete(string fileName)
        {
            if (FailDelete) return false;
            Stored.Remove(fileName);
            return true;
        }
    }

    private sealed class NoEnv : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "t";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static IFormFile Png()
    {
        using var bmp = new SKBitmap(400, 300);
        bmp.Erase(SKColors.Teal);
        using var img = SKImage.FromBitmap(bmp);
        var bytes = img.Encode(SKEncodedImageFormat.Png, 100).ToArray();
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "images", "a.png");
    }

    private static ImageStore Store(IImageFiles files) =>
        new(Options.Create(new ImageOptions()), new NoEnv(), files);

    [Fact]
    public async Task Save_puts_the_full_image_and_the_thumbnail_and_delete_removes_both()
    {
        var files = new MemoryFiles();
        var store = Store(files);
        var (name, error) = await store.SaveAsync(Png());
        Assert.Null(error);
        Assert.Equal(new[] { name + ".webp", name + "_t.webp" }.OrderBy(x => x), files.Stored.Keys.OrderBy(x => x));

        Assert.True(store.Delete(name!));
        Assert.Empty(files.Stored);
    }

    [Fact]
    public async Task A_failing_put_returns_an_error_and_leaves_nothing_behind()
    {
        var files = new MemoryFiles { FailPut = true };
        var (name, error) = await Store(files).SaveAsync(Png());
        Assert.Null(name);
        Assert.NotNull(error);
        Assert.Empty(files.Stored);
    }

    [Fact]
    public async Task Delete_reports_failure_so_the_caller_can_try_again_later()
    {
        var files = new MemoryFiles();
        var store = Store(files);
        var (name, _) = await store.SaveAsync(Png());
        files.FailDelete = true;
        Assert.False(store.Delete(name!));
        Assert.Equal(2, files.Stored.Count);
    }

    [Fact]
    public void Urls_follow_the_configured_prefix()
    {
        Assert.Equal("/uploads/abc.webp", ImageStore.Url("abc"));
        Assert.Equal("/uploads/abc_t.webp", ImageStore.ThumbUrl("abc"));
    }
}
