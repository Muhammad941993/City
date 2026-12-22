using Microsoft.Extensions.Options;
using SkiaSharp;

namespace CityGuide.Web.Services;

public class ImageOptions
{
    /// <summary>Folder for uploaded images. Relative paths are resolved under wwwroot.</summary>
    public string UploadPath { get; set; } = "uploads";
    /// <summary>Largest photo accepted, in bytes (5 MB). The forms check it in the browser before uploading, and the server checks again.</summary>
    public long MaxBytes { get; set; } = 5 * 1024 * 1024;
    public int FullWidth { get; set; } = 1280;
    public int ThumbWidth { get; set; } = 480;
    public int Quality { get; set; } = 75;

    /// <summary>Where the files live: "disk" (default, <see cref="UploadPath"/>) or "r2" (Cloudflare R2, see <see cref="R2Options"/>).</summary>
    public string Storage { get; set; } = "disk";
}

/// <summary>Where the finished image files are kept. The disk and Cloudflare R2 are the two implementations.</summary>
public interface IImageFiles
{
    Task PutAsync(string fileName, byte[] data, CancellationToken ct = default);

    /// <summary>Removes one file. True when it is gone afterwards (also when it never existed); false on a failure worth retrying.</summary>
    bool Delete(string fileName);
}

/// <summary>Stores the files in a folder (local development, and the first production setup).</summary>
public class DiskImageFiles : IImageFiles
{
    private readonly string _root;

    public DiskImageFiles(IOptions<ImageOptions> opt, IWebHostEnvironment env)
    {
        _root = AppPaths.Resolve(opt.Value.UploadPath, env.ContentRootPath);
        Directory.CreateDirectory(_root);
    }

    public Task PutAsync(string fileName, byte[] data, CancellationToken ct = default) =>
        File.WriteAllBytesAsync(Path.Combine(_root, fileName), data, ct);

    public bool Delete(string fileName)
    {
        try
        {
            var path = Path.Combine(_root, fileName);
            if (File.Exists(path)) File.Delete(path);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }
}

/// <summary>
/// Decodes uploads (rejecting anything that is not an image), fixes phone-camera rotation,
/// and stores a compressed WebP plus a thumbnail so pages stay light on mobile data.
/// Re-encoding also drops EXIF metadata such as GPS location.
/// </summary>
public class ImageStore
{
    private const long MaxPixels = 50_000_000;

    private static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    /// <summary>
    /// One photo is processed at a time in the whole app; the others wait. An opened photo needs many times its file size
    /// in memory, and the hosting plan's memory is small.
    /// </summary>
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    private readonly ImageOptions _opt;
    private readonly IImageFiles _files;

    /// <summary>With no <paramref name="files"/> the images go to the upload folder of <see cref="ImageOptions"/>.</summary>
    public ImageStore(IOptions<ImageOptions> opt, IWebHostEnvironment env, IImageFiles? files = null)
    {
        _opt = opt.Value;
        _files = files ?? new DiskImageFiles(opt, env);
    }

    /// <summary>
    /// The address in front of a file name: "/uploads" for files on the API's disk, the public bucket address for R2.
    /// Set once at startup (Program.cs).
    /// </summary>
    public static string UrlPrefix { get; set; } = "/uploads";

    public static string Url(string fileName) => $"{UrlPrefix}/{fileName}.webp";
    public static string ThumbUrl(string fileName) => $"{UrlPrefix}/{fileName}_t.webp";

    /// <summary>Saves the image and returns its base file name, or an Arabic error message.</summary>
    public async Task<(string? FileName, string? Error)> SaveAsync(IFormFile file, CancellationToken ct = default)
    {
        if (file.Length == 0)
            return (null, "الملف فاضي.");
        if (file.Length > _opt.MaxBytes)
            return (null, $"الصورة أكبر من {_opt.MaxBytes / 1024 / 1024} ميجا.");

        using var buffer = new MemoryStream((int)file.Length);
        await using (var s = file.OpenReadStream())
            await s.CopyToAsync(buffer, ct);
        buffer.Position = 0;

        var name = Guid.NewGuid().ToString("N");
        byte[]? full, thumb;
        string? error;
        await OneAtATime.WaitAsync(ct);
        try
        {
            error = Process(buffer, out full, out thumb);
        }
        finally
        {
            OneAtATime.Release();
        }
        if (error is not null)
            return (null, error);

        try
        {
            await _files.PutAsync(name + ".webp", full!, ct);
            await _files.PutAsync(name + "_t.webp", thumb!, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Delete(name);
            return (null, "مقدرناش نحفظ الصورة.");
        }
        return (name, null);
    }

    private string? Process(Stream input, out byte[]? full, out byte[]? thumb)
    {
        full = thumb = null;
        using var codec = SKCodec.Create(input);
        if (codec is null)
            return "الملف ده مش صورة.";
        if ((long)codec.Info.Width * codec.Info.Height > MaxPixels)
            return "أبعاد الصورة كبيرة جداً.";

        using var decoded = Decode(codec);
        if (decoded is null)
            return "مقدرناش نقرا الصورة.";

        using var oriented = Orient(decoded, codec.EncodedOrigin);
        var source = oriented ?? decoded;

        full = EncodeWebp(source, _opt.FullWidth);
        thumb = EncodeWebp(source, _opt.ThumbWidth);
        return full is null || thumb is null ? "مقدرناش نحفظ الصورة." : null;
    }

    /// <summary>
    /// Opens the photo at the smallest size that is still at least <see cref="ImageOptions.FullWidth"/> wide.
    /// JPEG (every phone photo) can be opened at 1/8 steps, which saves most of the memory. Formats that cannot, like PNG, open at full size.
    /// </summary>
    private SKBitmap? Decode(SKCodec codec)
    {
        var info = codec.Info;
        var sideways = SwapsSides(codec.EncodedOrigin); // the width we show is the stored height
        for (var eighths = 1; eighths < 8; eighths++)
        {
            var size = codec.GetScaledDimensions(eighths / 8f);
            if (size.Width >= info.Width || (sideways ? size.Height : size.Width) < _opt.FullWidth)
                continue;
            var alpha = info.AlphaType == SKAlphaType.Unpremul ? SKAlphaType.Premul : info.AlphaType;
            return SKBitmap.Decode(codec, new SKImageInfo(size.Width, size.Height, info.ColorType, alpha));
        }
        return SKBitmap.Decode(codec);
    }

    private static bool SwapsSides(SKEncodedOrigin origin) =>
        origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

    private byte[]? EncodeWebp(SKBitmap source, int maxWidth)
    {
        SKBitmap? resized = null;
        try
        {
            var bmp = source;
            if (source.Width > maxWidth)
            {
                var h = Math.Max(1, (int)Math.Round(source.Height * (maxWidth / (double)source.Width)));
                resized = source.Resize(new SKImageInfo(maxWidth, h), Sampling);
                if (resized is null) return null;
                bmp = resized;
            }

            using var image = SKImage.FromBitmap(bmp);
            using var data = image.Encode(SKEncodedImageFormat.Webp, _opt.Quality);
            return data?.ToArray();
        }
        finally
        {
            resized?.Dispose();
        }
    }

    /// <summary>Applies the EXIF orientation; returns null when nothing needs to change.</summary>
    private static SKBitmap? Orient(SKBitmap src, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default)
            return null;

        var swap = SwapsSides(origin);
        int w = src.Width, h = src.Height;
        var dst = new SKBitmap(swap ? h : w, swap ? w : h);
        using var canvas = new SKCanvas(dst);

        switch (origin)
        {
            case SKEncodedOrigin.TopRight:
                canvas.Scale(-1, 1, w / 2f, 0);
                break;
            case SKEncodedOrigin.BottomRight:
                canvas.RotateDegrees(180, w / 2f, h / 2f);
                break;
            case SKEncodedOrigin.BottomLeft:
                canvas.Scale(1, -1, 0, h / 2f);
                break;
            case SKEncodedOrigin.LeftTop:
                canvas.Scale(-1, 1, h / 2f, 0);
                canvas.Translate(h, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightTop:
                canvas.Translate(h, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightBottom:
                canvas.Scale(-1, 1, h / 2f, 0);
                canvas.Translate(0, w);
                canvas.RotateDegrees(270);
                break;
            case SKEncodedOrigin.LeftBottom:
                canvas.Translate(0, w);
                canvas.RotateDegrees(270);
                break;
        }

        canvas.DrawBitmap(src, 0, 0);
        return dst;
    }

    /// <summary>Removes both files of an image. True when both are gone; false when one could not be removed (try again later).</summary>
    public bool Delete(string fileName)
    {
        // File names are generated GUIDs; never trust anything else as a path.
        if (!Guid.TryParseExact(fileName, "N", out _))
            return true;
        var full = _files.Delete(fileName + ".webp");
        var thumb = _files.Delete(fileName + "_t.webp");
        return full && thumb;
    }
}
