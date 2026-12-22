using System.Text;
using CityGuide.Web.Api;
using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<SiteOptions>(builder.Configuration.GetSection("Site"));
builder.Services.Configure<ImageOptions>(builder.Configuration.GetSection("Images"));
builder.Services.Configure<TurnstileOptions>(builder.Configuration.GetSection("Turnstile"));
builder.Services.Configure<FrontendOptions>(builder.Configuration.GetSection("Frontend"));

// Development-only: run without PostgreSQL (data is lost on restart). Enable with Database:InMemory=true.
var useInMemory = builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("Database:InMemory");
builder.Services.AddSingleton<PublicCache>();
builder.Services.AddSingleton<PublicCacheInterceptor>();
builder.Services.AddDbContext<AppDbContext>((services, o) =>
{
    o.AddInterceptors(services.GetRequiredService<PublicCacheInterceptor>()); // a save empties the public cache
    if (useInMemory) o.UseInMemoryDatabase(builder.Configuration["Database:InMemoryName"] ?? "cityguide-dev");
    else o.UseNpgsql(builder.Configuration.GetConnectionString("Default"));
});

builder.Services
    .AddIdentity<IdentityUser, IdentityRole>(o =>
    {
        o.Password.RequiredLength = 10;
        o.Password.RequireNonAlphanumeric = false;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders(); // includes the authenticator-app provider used by 2-step login

// CORS: the browser-only frontend (another site, *.pages.dev) calls this API with cookies, so it must be named here.
// Forged cross-site POSTs are stopped by OriginGuard (cookies are SameSite=None in production, see CrossSiteCookies).
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
{
    if (allowedOrigins.Length > 0)
        p.WithOrigins(allowedOrigins.Select(x => x.TrimEnd('/')).ToArray());
    p.AllowAnyHeader().AllowAnyMethod().AllowCredentials();
}));
// The first step of 2-step login keeps its state in a cookie too.
builder.Services.Configure<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>(IdentityConstants.TwoFactorUserIdScheme, o =>
{
    o.Cookie.SameSite = CrossSiteCookies.SameSite(builder.Configuration, builder.Environment);
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});

// "Remember this browser" for 2-step login lasts 30 days.
builder.Services.Configure<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>(IdentityConstants.TwoFactorRememberMeScheme, o =>
{
    o.ExpireTimeSpan = TimeSpan.FromDays(30);
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = CrossSiteCookies.SameSite(builder.Configuration, builder.Environment);
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});

// Persist login-cookie keys across restarts/redeploys when a folder is configured (production).
if (builder.Configuration["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
{
    builder.Services.AddDataProtection()
        .PersistKeysToFileSystem(new DirectoryInfo(AppPaths.Resolve(keysPath, builder.Environment.ContentRootPath)))
        .SetApplicationName("CityGuide");
}

builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/admin/login";
    o.AccessDeniedPath = "/admin/login";
    o.Cookie.Name = "cg.admin";
    o.ExpireTimeSpan = TimeSpan.FromDays(7);
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = CrossSiteCookies.SameSite(builder.Configuration, builder.Environment);
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    o.SlidingExpiration = true;
    // The JSON API answers 401/403 instead of redirecting to the login page (the frontend sends the visitor there itself).
    o.Events.OnRedirectToLogin = ctx =>
    {
        if (CityGuide.Web.Api.FrontendGate.IsApi(ctx.Request.Path)) ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
        else ctx.Response.Redirect(ctx.RedirectUri);
        return Task.CompletedTask;
    };
    o.Events.OnRedirectToAccessDenied = ctx =>
    {
        if (CityGuide.Web.Api.FrontendGate.IsApi(ctx.Request.Path)) ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        else ctx.Response.Redirect(ctx.RedirectUri);
        return Task.CompletedTask;
    };
});

builder.Services.AddRazorPages(o =>
{
    // Only the site admin has an account; visitors never log in.
    o.Conventions.AuthorizeFolder("/Admin");
    o.Conventions.AllowAnonymousToPage("/Admin/Login");
    o.Conventions.AllowAnonymousToPage("/Admin/LoginCode"); // second login step: the password already passed
})
// Pages of a switched-off feature (see Features) answer 404.
.AddMvcOptions(o => o.Filters.AddService<FeaturePageFilter>());
builder.Services.AddSingleton<FeaturePageFilter>();

// Emit Arabic as-is instead of &#x...; entities (smaller, readable pages).
builder.Services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(o =>
    o.TextEncoderSettings = new System.Text.Encodings.Web.TextEncoderSettings(System.Text.Unicode.UnicodeRanges.All));

builder.Services.AddSingleton<CityClock>();
builder.Services.AddSingleton<FeatureService>();
builder.Services.AddScoped<SuggestionService>();
builder.Services.AddScoped<DirectoryQueries>();

// JSON API for the separate frontend (decision 026). Enums travel as names ("Sale", not 0) and Arabic as-is.
builder.Services.AddScoped<ApiMapper>();
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
    o.SerializerOptions.Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All);
    // Numbers are always JSON numbers (the web default also accepts "12"), so the generated TypeScript types say `number`.
    o.SerializerOptions.NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict;
});
builder.Services.AddOpenApi();
var rateLimits = builder.Configuration.GetSection("RateLimits").Get<RateLimitOptions>() ?? new RateLimitOptions();
builder.Services.AddRateLimiter(o => RateLimits.Configure(o, rateLimits));
builder.Services.AddSingleton<SiteSettingsService>();
// Where photos are kept: the disk (default) or Cloudflare R2 (decision 051).
builder.Services.Configure<R2Options>(builder.Configuration.GetSection("R2"));
if (string.Equals(builder.Configuration["Images:Storage"], "r2", StringComparison.OrdinalIgnoreCase))
{
    var r2 = builder.Configuration.GetSection("R2").Get<R2Options>() ?? new R2Options();
    if (R2Options.Problem(r2) is { } r2Problem)
        throw new InvalidOperationException(r2Problem);
    builder.Services.AddSingleton<IImageFiles, R2ImageFiles>();
    ImageStore.UrlPrefix = r2.PublicBaseUrl.TrimEnd('/');
}
else
{
    builder.Services.AddSingleton<IImageFiles, DiskImageFiles>();
}
builder.Services.AddSingleton<ImageStore>();
builder.Services.AddScoped<Moderation>();
builder.Services.AddScoped<PlaceImport>();
builder.Services.AddScoped<IDbHealth, DbHealth>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<AdminLog>();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<Turnstile>();
builder.Services.Configure<ListingJobOptions>(builder.Configuration.GetSection("Listings"));
builder.Services.AddScoped<ListingCleanup>();
builder.Services.AddHostedService<ExpiryService>();

// Behind nginx on a Linux server, nginx sets X-Forwarded-For and the app believes it. On SmarterASP.NET (IIS, decision 041)
// nothing in front sets that header, so a visitor could write their own and dodge the per-IP limits: there,
// ReverseProxy:TrustForwardedHeaders=false.
var trustForwarded = builder.Configuration.GetValue("ReverseProxy:TrustForwardedHeaders", true);
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

// Small request bodies by default; the photo-upload endpoints raise their own limit. Kestrel (Linux) and IIS (Windows).
const long DefaultMaxBody = 2 * 1024 * 1024;
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = DefaultMaxBody);
builder.Services.Configure<IISServerOptions>(o => o.MaxRequestBodySize = DefaultMaxBody);

// JSON answers travel compressed (decision 059). IIS compresses HTML by itself but not JSON.
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.MimeTypes = ["application/json"];
});

var app = builder.Build();

if (trustForwarded)
    app.UseForwardedHeaders();
// Not for the admin API: its answers can hold secrets (the 2-step key), and compressing a secret can leak it (BREACH attack).
app.UseWhen(ctx => !ctx.Request.Path.StartsWithSegments(PublicApi.Prefix + "/admin"), site => site.UseResponseCompression());
// CORS first: preflight (OPTIONS) answers must not meet the gate, and refusals still carry the CORS headers.
// A NUL character in the address, the query string or a JSON body can only be an attack (the database refuses it): turned away at the door.
app.UseMiddleware<NulGuard>();
app.UseCors();
app.UseMiddleware<OriginGuard>();
app.UseMiddleware<SecurityHeadersMiddleware>();
// Once the Pages site serves the pages, this app answers only the API and the files the browser needs from it.
if (app.Services.GetRequiredService<IOptions<FrontendOptions>>().Value.ApiOnly)
    app.UseMiddleware<ApiHostFilter>();

if (StartupChecks.AdminPasswordProblem(app.Configuration["Admin:Password"], app.Environment.IsDevelopment()) is { } problem)
    throw new InvalidOperationException(problem);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // API callers get a JSON error, not the HTML error page.
    app.UseWhen(ctx => FrontendGate.IsApi(ctx.Request.Path), api => api.UseExceptionHandler(e => e.Run(ctx =>
        ctx.Response.WriteAsJsonAsync(new { status = 500, title = "Server error" }))));
    app.UseHsts();
}

// HTML "not found" page for the site; API answers keep their own (empty or JSON) body.
app.UseWhen(ctx => !FrontendGate.IsApi(ctx.Request.Path), site => site.UseStatusCodePagesWithReExecute("/NotFound", "?code={0}"));

app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        // Uploaded images never change (new upload = new file name), so cache them for a long time.
        if (ctx.Context.Request.Path.StartsWithSegments("/uploads"))
            ctx.Context.Response.Headers.CacheControl = "public,max-age=31536000,immutable";
    },
});

// An upload folder outside wwwroot (production: App_Data/uploads, or an absolute path) is served at /uploads too.
var imageOptions = app.Services.GetRequiredService<IOptions<ImageOptions>>().Value;
var uploadsRoot = AppPaths.Resolve(imageOptions.UploadPath, app.Environment.ContentRootPath);
if (!AppPaths.IsInside(uploadsRoot, app.Environment.WebRootPath))
{
    Directory.CreateDirectory(uploadsRoot);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(uploadsRoot),
        RequestPath = "/uploads",
        OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "public,max-age=31536000,immutable",
    });
}

// Static files are served above, so they are not bot-filtered or rate limited.
if (app.Configuration.GetValue("Security:BlockBots", true))
    app.UseMiddleware<BotFilterMiddleware>();

app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapRazorPages();
app.MapPublicApi();

// API description (OpenAPI) at /openapi/v1.json, for generating the frontend's TypeScript types. Development only.
if (app.Environment.IsDevelopment())
    app.MapOpenApi();

// "Add to home screen" data. Generated (not a static file) so the name follows the city name set in /admin/settings.
app.MapGet("/site.webmanifest", (IOptions<SiteOptions> site) => Results.Json(new
{
    name = site.Value.SiteName,
    short_name = site.Value.SiteName,
    description = "أرقام المحلات والخدمات والطوارئ في مكان واحد",
    lang = "ar",
    dir = "rtl",
    start_url = "/",
    scope = "/",
    display = "standalone",
    theme_color = "#0B7A83",
    background_color = "#F0F2F5",
    icons = new object[]
    {
        new { src = "/img/icon-192.png", sizes = "192x192", type = "image/png", purpose = "any" },
        new { src = "/img/icon-512.png", sizes = "512x512", type = "image/png", purpose = "any" },
        new { src = "/img/icon-maskable-512.png", sizes = "512x512", type = "image/png", purpose = "maskable" },
    },
}, contentType: "application/manifest+json"));

// Uptime monitors call this every few minutes (see docs/SECURITY.md, "Monitoring").
app.MapMethods(HealthEndpoint.Path, ["GET", "HEAD"], HealthEndpoint.HandleAsync);

app.MapGet("/robots.txt", (IOptions<SiteOptions> site) =>
{
    var sb = new StringBuilder("User-agent: *\nDisallow: /admin\nDisallow: /search\nDisallow: /suggestions\n");
    if (site.Value.BaseUrl is { Length: > 0 } baseUrl)
        sb.Append($"Sitemap: {baseUrl.TrimEnd('/')}/sitemap.xml\n");
    return Results.Text(sb.ToString(), "text/plain");
});

app.MapGet("/sitemap.xml", async (AppDbContext db, HttpContext ctx, IOptions<SiteOptions> site, FeatureService features) =>
{
    // Same rule as the pages: Site:BaseUrl when set (it must be the public frontend address), else this request's host.
    var baseUrl = Seo.BaseUrl(site.Value, ctx.Request);
    var now = DateTime.UtcNow;
    var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">\n");
    void Add(string path, DateTime? modified = null)
    {
        sb.Append("<url><loc>").Append(System.Security.SecurityElement.Escape(baseUrl + path)).Append("</loc>");
        if (modified is { } m) sb.Append("<lastmod>").Append(m.ToString("yyyy-MM-dd")).Append("</lastmod>");
        sb.Append("</url>\n");
    }

    Add("/");
    Add("/directory");
    var propertiesOn = features.IsEnabled(Features.Properties);
    if (propertiesOn)
    {
        Add("/properties");
        Add("/properties?purpose=Rent");
    }
    foreach (var slug in await db.Categories.Where(c => c.ParentId == null).Select(c => c.Slug).ToListAsync())
        Add($"/directory/{slug}");
    foreach (var p in await db.Places.Where(p => p.Status == ListingStatus.Published && p.EditOfPlaceId == null)
                 .Select(p => new { p.Id, p.UpdatedAt }).ToListAsync())
        Add($"/places/{p.Id}", p.UpdatedAt);
    if (propertiesOn)
    foreach (var p in await db.Properties.WherePubliclyVisible(now).Where(p => p.Kind == ListingKind.Offer).Select(p => new { p.Id, p.UpdatedAt }).ToListAsync())
        Add($"/properties/{p.Id}", p.UpdatedAt);

    sb.Append("</urlset>");
    return Results.Text(sb.ToString(), "application/xml");
});

await Seeder.RunAsync(app.Services, app.Configuration, app.Logger);

// Development only: Database:SeedDemo=true adds extra sections full of places for layout and pagination testing.
if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Database:SeedDemo"))
{
    using var demoScope = app.Services.CreateScope();
    await DemoData.SeedAsync(demoScope.ServiceProvider.GetRequiredService<AppDbContext>());
}

app.Run();

public partial class Program;
