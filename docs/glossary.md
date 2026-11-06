# Glossary

Terms used in this project, explained simply. Alphabetical.

---

### Content-Security-Policy (CSP)
**What it is:** A response header telling the browser exactly which scripts, styles, fonts and frames a page may load; everything else is blocked. It limits the damage if an attacker ever manages to inject code into a page.
**In this project:** Set in `Services/SecurityMiddleware.cs`. Because it forbids inline `onclick=`/`<script>`, page behaviour lives in `wwwroot/js/site.js` and uses `data-*` attributes (decision 010).

### EF Core (Entity Framework Core)
**What it is:** A library that lets C# code read and write a database using objects instead of hand-written SQL.
**In this project:** `AppDbContext` in `src/CityGuide.Web/Data`; providers are Npgsql (PostgreSQL) or in-memory (decision 002).

### Feature flag
**What it is:** An on/off switch that shows or hides a feature without changing code.
**In this project:** The `FeatureSettings` table, managed at `/admin/settings` (decision 003).

### HSTS (HTTP Strict Transport Security)
**What it is:** A header that tells browsers to use HTTPS only for this site from now on, so nobody can downgrade a visit to plain HTTP.
**In this project:** Sent by `app.UseHsts()` in production (`Program.cs`); certbot sets up the HTTPS itself.

### In-memory database
**What it is:** A fake database that lives in the app's RAM and disappears when the app stops.
**In this project:** Used only in Development when `Database:InMemory=true` (decision 002).

### NuGet package
**What it is:** A downloadable library for .NET projects, listed in the `.csproj` file.
**In this project:** EF Core, Identity, Npgsql, SkiaSharp and others; see the `.csproj` files (decision 001).

### Page filter
**What it is:** Code that runs before and after every Razor Page handler, so one rule can apply to many pages at once.
**In this project:** `FeaturePageFilter` returns 404 for pages of a switched-off feature (decision 003).

### Rate limiting
**What it is:** Capping how many requests one visitor (here, one IP address) can make in a time window; extra requests get HTTP 429 "Too Many Requests".
**In this project:** `Services/RateLimits.cs` limits page views overall, the directory, search, admin login, the public forms and `/suggestions` (decisions 008 and 010). The numbers are configurable in `appsettings.json` under `RateLimits`.

### Target framework
**What it is:** The .NET version a project is built to run on (for example `net10.0`).
**In this project:** Set in each `.csproj` file (decision 001).

### User-Agent
**What it is:** A request header where the browser or program names itself (for example `Mozilla/5.0 ... Chrome` or `python-requests/2.31`). Easy to fake, so it only catches lazy bots.
**In this project:** `BotFilterMiddleware` rejects empty or default scraper-library values and always allows search engines and WhatsApp previews (decision 010).
