using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;

namespace CityGuide.Web.Services;

/// <summary>Cloudflare R2 settings, section "R2". Used when <c>Images:Storage</c> is "r2".</summary>
public class R2Options
{
    public string AccountId { get; set; } = "";
    public string AccessKey { get; set; } = "";
    public string SecretKey { get; set; } = "";
    public string Bucket { get; set; } = "";

    /// <summary>Public address of the bucket (the r2.dev address or your own domain), no trailing slash. Visitors load photos from here.</summary>
    public string PublicBaseUrl { get; set; } = "";

    /// <summary>What is missing for production start-up, or null when the settings are complete.</summary>
    public static string? Problem(R2Options o)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(o.AccountId)) missing.Add("R2:AccountId");
        if (string.IsNullOrWhiteSpace(o.AccessKey)) missing.Add("R2:AccessKey");
        if (string.IsNullOrWhiteSpace(o.SecretKey)) missing.Add("R2:SecretKey");
        if (string.IsNullOrWhiteSpace(o.Bucket)) missing.Add("R2:Bucket");
        if (string.IsNullOrWhiteSpace(o.PublicBaseUrl)) missing.Add("R2:PublicBaseUrl");
        if (missing.Count > 0)
            return $"Images:Storage is \"r2\" but these settings are empty: {string.Join(", ", missing)}.";
        if (!Uri.TryCreate(o.PublicBaseUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return "R2:PublicBaseUrl must be a full https address, like https://pub-xxxx.r2.dev";
        return null;
    }
}

/// <summary>Keeps the image files in a Cloudflare R2 bucket (S3-compatible API).</summary>
public sealed class R2ImageFiles : IImageFiles, IDisposable
{
    private readonly IAmazonS3 _s3;
    private readonly string _bucket;

    public R2ImageFiles(IOptions<R2Options> options) : this(options.Value, null) { }

    /// <summary>`handler` lets tests see the requests without a network.</summary>
    public R2ImageFiles(R2Options o, HttpMessageHandler? handler)
    {
        _bucket = o.Bucket;
        var config = new AmazonS3Config
        {
            ServiceURL = $"https://{o.AccountId}.r2.cloudflarestorage.com",
            ForcePathStyle = true,
            AuthenticationRegion = "auto",
            // R2 does not accept the extra checksum headers newer SDK versions add by default.
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
        };
        if (handler is not null)
            config.HttpClientFactory = new HandlerFactory(handler);
        _s3 = new AmazonS3Client(new BasicAWSCredentials(o.AccessKey, o.SecretKey), config);
    }

    public async Task PutAsync(string fileName, byte[] data, CancellationToken ct = default)
    {
        using var body = new MemoryStream(data);
        var request = new PutObjectRequest
        {
            BucketName = _bucket,
            Key = fileName,
            InputStream = body,
            ContentType = "image/webp",
            UseChunkEncoding = false,
            DisablePayloadSigning = true, // https already protects the upload; R2 accepts unsigned payloads
        };
        // File names are random and never change, so browsers and Cloudflare may keep them for a year.
        request.Headers.CacheControl = "public, max-age=31536000, immutable";
        await _s3.PutObjectAsync(request, ct);
    }

    public bool Delete(string fileName)
    {
        try
        {
            // Deleting a file that is not there is a success in S3, so a retry after a half-finished delete is safe.
            _s3.DeleteObjectAsync(_bucket, fileName).GetAwaiter().GetResult();
            return true;
        }
        catch (Exception e) when (e is AmazonServiceException or HttpRequestException or TaskCanceledException)
        {
            return false;
        }
    }

    public void Dispose() => _s3.Dispose();

    private sealed class HandlerFactory(HttpMessageHandler handler) : HttpClientFactory
    {
        public override HttpClient CreateHttpClient(IClientConfig clientConfig) => new(handler, disposeHandler: false);
    }
}
