# Glossary

Terms used in this project, explained simply. Alphabetical.

---

### Audit log (admin action log)
**What it is:** A permanent record of who did what and when, kept separate from the data that was changed so it survives deletions.
**In this project:** The `AdminLog` table, written by `Services/AdminLog.cs` and shown at `/admin/log` (decision 023).

### BOM (byte order mark)
**What it is:** An invisible 3-byte marker at the start of a UTF-8 text file. Excel writes one when you save «CSV UTF-8» and needs one to show Arabic correctly when opening a file.
**In this project:** The import ignores it when reading; the downloadable template includes it (decision 016).

### Canonical URL
**What it is:** A `<link rel="canonical">` tag telling search engines which address is the "real" one for a page, so `/places/5?utm_source=whatsapp` and `/places/5` count as one page instead of two.
**In this project:** Added in `_Layout.cshtml` by `Seo.Canonical`, which drops tracking parameters (decision 021).

### Content-Security-Policy (CSP)
**What it is:** A response header telling the browser exactly which scripts, styles, fonts and frames a page may load; everything else is blocked. It limits the damage if an attacker ever manages to inject code into a page.
**In this project:** Set in `Services/SecurityMiddleware.cs`. Because it forbids inline `onclick=`/`<script>`, page behaviour lives in `wwwroot/js/site.js` and uses `data-*` attributes (decision 010).

### CSV (comma-separated values)
**What it is:** A plain-text spreadsheet: one row per line, cells separated by a delimiter. Cells with commas or line breaks are wrapped in quotes.
**In this project:** The format of the bulk place import (`Services/PlaceImport.cs`, decision 016).

### Delimiter
**What it is:** The character separating cells in a CSV: `,` `;` or a tab. Excel picks it from the computer's regional settings, so Egyptian and European machines often produce `;`.
**In this project:** `PlaceImport` reads the header line and picks the most common of the three.

### EF Core (Entity Framework Core)
**What it is:** A library that lets C# code read and write a database using objects instead of hand-written SQL.
**In this project:** `AppDbContext` in `src/CityGuide.Web/Data`; providers are Npgsql (PostgreSQL) or in-memory (decision 002).

### Feature flag
**What it is:** An on/off switch that shows or hides a feature without changing code.
**In this project:** The `FeatureSettings` table, managed at `/admin/settings` (decision 003).

### Health check
**What it is:** A tiny web address a program can call to ask "are you working?". It answers 200 when healthy and 503 when not.
**In this project:** `/healthz` reports whether the app can reach its database (decision 020, `Services/Health.cs`).

### HSTS (HTTP Strict Transport Security)
**What it is:** A header that tells browsers to use HTTPS only for this site from now on, so nobody can downgrade a visit to plain HTTP.
**In this project:** Sent by `app.UseHsts()` in production (`Program.cs`); certbot sets up the HTTPS itself.

### In-memory database
**What it is:** A fake database that lives in the app's RAM and disappears when the app stops.
**In this project:** Used only in Development when `Database:InMemory=true` (decision 002).

### JSON-LD (structured data)
**What it is:** A block of JSON in the page (`<script type="application/ld+json">`) that describes the page in schema.org vocabulary, such as "this is a LocalBusiness with this phone and these opening hours". Search engines read it; browsers never run it.
**In this project:** `Seo.PlaceJsonLd` on place pages and `Seo.WebSiteJsonLd` on the home page (decision 021).

### Memory cache (IMemoryCache)
**What it is:** A key-value store inside the running app's RAM where entries expire after a set time and vanish on restart.
**In this project:** Holds an uploaded import file for 30 minutes between preview and confirm (decision 016).

### Migration (EF Core)
**What it is:** A generated C# file describing one change to the database structure, applied in order when the app starts.
**In this project:** `Data/Migrations/*AddPlaceImportBatch*` adds `Places.ImportBatchId` (decision 018).

### noindex
**What it is:** A `<meta name="robots" content="noindex">` tag asking search engines not to list a page in results (visitors can still open it).
**In this project:** Admin, search, add-forms and district-filtered category lists (decision 021).

### Normalization (of names)
**What it is:** Reducing text to a standard form before comparing, so trivially different spellings match.
**In this project:** `PlaceImport.NameKey` ignores spaces, case, diacritics and the أ/إ/آ and ى/ي variants when matching categories, areas and duplicate names.

### NuGet package
**What it is:** A downloadable library for .NET projects, listed in the `.csproj` file.
**In this project:** EF Core, Identity, Npgsql, SkiaSharp and others; see the `.csproj` files (decision 001).

### Page filter
**What it is:** Code that runs before and after every Razor Page handler, so one rule can apply to many pages at once.
**In this project:** `FeaturePageFilter` returns 404 for pages of a switched-off feature (decision 003).

### pg_dump
**What it is:** PostgreSQL's built-in tool that writes the whole database out as a text file of SQL commands; replaying that file (with `psql`) rebuilds the database.
**In this project:** Run nightly by `deploy/backup.sh` (decision 020).

### Rate limiting
**What it is:** Capping how many requests one visitor (here, one IP address) can make in a time window; extra requests get HTTP 429 "Too Many Requests".
**In this project:** `Services/RateLimits.cs` limits page views overall, the directory, search, admin login, the public forms and `/suggestions` (decisions 008 and 010). The numbers are configurable in `appsettings.json` under `RateLimits`.

### Recovery codes
**What it is:** Single-use backup codes that let you log in when you cannot reach your authenticator app. Each works once.
**In this project:** 10 are created when 2-step login is turned on and shown once (decision 019, `/admin/security`).

### systemd timer
**What it is:** Linux's built-in scheduler: a `.timer` file starts a matching `.service` at set times. Unlike cron, `Persistent=true` makes it run once after boot if the server was off at the scheduled time.
**In this project:** `deploy/cityguide-backup.timer` starts the nightly backup (decision 020).

### Target framework
**What it is:** The .NET version a project is built to run on (for example `net10.0`).
**In this project:** Set in each `.csproj` file (decision 001).

### TOTP (time-based one-time password)
**What it is:** The 6-digit code an authenticator app shows, recomputed every 30 seconds from a secret key shared once (by QR code) and the current time. Server and phone both compute it, so nothing is sent to your phone.
**In this project:** Admin 2-step login; the phone's clock must be correct (decision 019).

### Uptime monitor
**What it is:** An outside service that calls your site every few minutes and emails or messages you when it stops answering.
**In this project:** Pointed at `/healthz`; setup steps are in `docs/SECURITY.md`.

### User-Agent
**What it is:** A request header where the browser or program names itself (for example `Mozilla/5.0 ... Chrome` or `python-requests/2.31`). Easy to fake, so it only catches lazy bots.
**In this project:** `BotFilterMiddleware` rejects empty or default scraper-library values and always allows search engines and WhatsApp previews (decision 010).

### Web app manifest
**What it is:** A small JSON file (`/site.webmanifest`) that tells a phone how to treat the site when added to the home screen: name, icons, colours, and whether to open without the browser bar (`display: standalone`).
**In this project:** Generated by `Program.cs` so the name follows the city name set in `/admin/settings` (decision 021).
