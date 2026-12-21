using System.Net;
using CityGuide.Web.Services;

namespace CityGuide.Tests;

/// <summary>Cloudflare R2 through the S3 API, checked without a network: a fake handler records what would be sent.</summary>
public class R2ImageFilesTests
{
    private sealed class Recorder(HttpStatusCode answer = HttpStatusCode.OK) : HttpMessageHandler
    {
        public readonly List<(HttpMethod Method, Uri Uri, string? ContentType, string? CacheControl)> Calls = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Content is not null) await request.Content.ReadAsByteArrayAsync(ct);
            Calls.Add((request.Method, request.RequestUri!, request.Content?.Headers.ContentType?.MediaType,
                request.Headers.TryGetValues("Cache-Control", out var cc) ? string.Join(",", cc) : request.Content?.Headers.TryGetValues("Cache-Control", out var cc2) == true ? string.Join(",", cc2) : null));
            return new HttpResponseMessage(answer) { Content = new StringContent("") };
        }
    }

    private static R2Options Options() => new()
    {
        AccountId = "acct123", AccessKey = "AKIAEXAMPLE", SecretKey = "secretsecretsecret",
        Bucket = "cityguide-photos", PublicBaseUrl = "https://pub-x.r2.dev",
    };

    [Fact]
    public async Task Put_uploads_the_file_to_the_bucket_as_webp_with_a_long_cache_time()
    {
        var rec = new Recorder();
        using var files = new R2ImageFiles(Options(), rec);
        await files.PutAsync("abc.webp", new byte[] { 1, 2, 3 });

        var call = Assert.Single(rec.Calls);
        Assert.Equal(HttpMethod.Put, call.Method);
        Assert.Equal("acct123.r2.cloudflarestorage.com", call.Uri.Host);
        Assert.Equal("/cityguide-photos/abc.webp", call.Uri.AbsolutePath);
        Assert.Equal("image/webp", call.ContentType);
        Assert.Contains("max-age=31536000", call.CacheControl);
    }

    [Fact]
    public void Delete_removes_the_object_and_reports_success()
    {
        var rec = new Recorder(HttpStatusCode.NoContent);
        using var files = new R2ImageFiles(Options(), rec);
        Assert.True(files.Delete("abc.webp"));
        var call = Assert.Single(rec.Calls);
        Assert.Equal(HttpMethod.Delete, call.Method);
        Assert.Equal("/cityguide-photos/abc.webp", call.Uri.AbsolutePath);
    }

    [Fact]
    public void Delete_reports_failure_when_R2_answers_with_an_error()
    {
        using var files = new R2ImageFiles(Options(), new Recorder(HttpStatusCode.InternalServerError));
        Assert.False(files.Delete("abc.webp"));
    }

    [Fact]
    public void Settings_are_checked_before_start()
    {
        Assert.Null(R2Options.Problem(Options()));

        var empty = R2Options.Problem(new R2Options());
        Assert.Contains("R2:AccountId", empty);
        Assert.Contains("R2:Bucket", empty);

        var o = Options();
        o.PublicBaseUrl = "http://pub-x.r2.dev";
        Assert.Contains("https", R2Options.Problem(o));
    }
}
