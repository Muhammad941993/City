# Glossary

Terms used in this project, explained simply. Alphabetical.

---

### Action (React Router)
**What it is:** A function on a page's route file that runs on the server when a form on that page is submitted (the counterpart of a loader, which runs when the page is opened).
**In this project:** `action` in `frontend/app/routes/suggestions.tsx` receives the form, calls the API, and redirects back. Decision 034.

### app_offline.htm
**What it is:** A file that, when placed in the root of an ASP.NET Core site on IIS, stops the app and shows the file's text instead, so the program files are not locked while you upload new ones. Delete it to start the app again.
**In this project:** Every API upload to SmarterASP.NET (`docs/SWITCHOVER.md`, step 3).

### Audit log (admin action log)
**What it is:** A permanent record of who did what and when, kept separate from the data that was changed so it survives deletions.
**In this project:** The `AdminLog` table, written by `Services/AdminLog.cs` and shown at `/admin/log` (decision 023).

### AutoDelete (property flag)
**What it is:** A yes/no setting on each property. Yes (the default): when its time ends, the property and its photos are deleted for good. No: it is only marked "expired" and stays for the admin.
**In this project:** `Property.AutoDelete`, handled by `Services/ListingCleanup.cs` (decision 052). The admin sets it on the property's edit page.

### BOM (byte order mark)
**What it is:** An invisible 3-byte marker at the start of a UTF-8 text file. Excel writes one when you save «CSV UTF-8» and needs one to show Arabic correctly when opening a file.
**In this project:** The import ignores it when reading; the downloadable template includes it (decision 016).

### Bucket (object storage)
**What it is:** A named container for files in a cloud storage service, like a folder you reach over the internet. Every file in it has a key (its name).
**In this project:** The R2 bucket `cityguide-photos` holds the property photos (decision 051).

### Burstable tier / SKU (Azure)
**What it is:** A "SKU" is Azure's name for a size/price option. The Burstable tier is the cheapest family of database sizes: it runs at a low baseline and saves up credits so it can briefly run faster when busy. B1ms = 1 vCore, 2 GB RAM; B2s = 2 vCores, 4 GB RAM.
**In this project:** The Azure PostgreSQL server `cityguidedb` (resource group `city-rg`). The free account covers B1ms only (decision 025).

### Canonical URL
**What it is:** A `<link rel="canonical">` tag telling search engines which address is the "real" one for a page, so `/places/5?utm_source=whatsapp` and `/places/5` count as one page instead of two.
**In this project:** Added in `_Layout.cshtml` by `Seo.Canonical`, which drops tracking parameters (decision 021).

### Cloudflare R2
**What it is:** Cloudflare's file storage. It speaks the same language as Amazon S3, gives 10 GB free per account, and charges nothing for downloads.
**In this project:** Optional home of the photos (`Images:Storage=r2`, `Services/R2ImageFiles.cs`, decisions 050–051).

### Content-Security-Policy (CSP)
**What it is:** A response header telling the browser exactly which scripts, styles, fonts and frames a page may load; everything else is blocked. It limits the damage if an attacker ever manages to inject code into a page.
**In this project:** Set in `Services/SecurityMiddleware.cs`. Because it forbids inline `onclick=`/`<script>`, page behaviour lives in `wwwroot/js/site.js` and uses `data-*` attributes (decision 010).

### CORS (Cross-Origin Resource Sharing)
**What it is:** A browser rule: a page may only read answers from another website if that website says "this site is allowed" in a header. Without it the browser hides the answer.
**In this project:** The pages (`*.pages.dev`) call the API on another address, so the API lists the allowed site in `Cors:AllowedOrigins` (`Program.cs`, decision 048).

### CSV (comma-separated values)
**What it is:** A plain-text spreadsheet: one row per line, cells separated by a delimiter. Cells with commas or line breaks are wrapped in quotes.
**In this project:** The format of the bulk place import (`Services/PlaceImport.cs`, decision 016).

### CSRF (cross-site request forgery)
**What it is:** An attack where another website makes your browser send a request (for example a form post) to a site you are logged in to. Defences: cookies marked SameSite=Strict (not sent from other sites) and checking the request's Origin header.
**In this project:** The admin cookie is SameSite=Strict and the Worker refuses admin POSTs from another origin (`isSameOrigin`). Decision 036.

### Delimiter
**What it is:** The character separating cells in a CSV: `,` `;` or a tab. Excel picks it from the computer's regional settings, so Egyptian and European machines often produce `;`.
**In this project:** `PlaceImport` reads the header line and picks the most common of the three.

### Direction override (bidi) characters
**What it is:** Invisible characters (like U+202E) that force text to display right-to-left or left-to-right, so "txt.exe" can be made to look like "exe.txt". They have no use in names or descriptions.
**In this project:** `TextClean` removes them from everything typed (decision 054).

### DTO (data transfer object)
**What it is:** A small class or record that only describes what an API sends, separate from the database entity, so private fields never leak and the database can change without breaking clients.
**In this project:** `Api/ApiModels.cs` (`PlaceCard`, `PropertyDetail`, ...) (decision 027).

### EF Core (Entity Framework Core)
**What it is:** A library that lets C# code read and write a database using objects instead of hand-written SQL.
**In this project:** `AppDbContext` in `src/CityGuide.Web/Data`; providers are Npgsql (PostgreSQL) or in-memory (decision 002).

### Env file (.env.smarter)
**What it is:** A plain text file of `NAME=value` lines holding settings and secrets for one place the app runs. It stays on your PC and is never committed.
**In this project:** `.env.smarter` in the project root holds every deploy setting. `deploy-api.ps1` writes the API's lines into the server's `web.config` (decision 045).

### Feature flag
**What it is:** An on/off switch that shows or hides a feature without changing code.
**In this project:** The `FeatureSettings` table, managed at `/admin/settings` (decision 003).

### Garbage collector (GC)
**What it is:** The part of .NET that frees memory the app no longer uses. Its "server" mode is faster but keeps more memory; "workstation" mode keeps less.
**In this project:** Workstation mode, set in `CityGuide.Web.csproj`, because the hosting memory is small (decision 062).

### Health check
**What it is:** A tiny web address a program can call to ask "are you working?". It answers 200 when healthy and 503 when not.
**In this project:** `/healthz` reports whether the app can reach its database (decision 020, `Services/Health.cs`).

### HSTS (HTTP Strict Transport Security)
**What it is:** A header that tells browsers to use HTTPS only for this site from now on, so nobody can downgrade a visit to plain HTTP.
**In this project:** Sent by `app.UseHsts()` in production (`Program.cs`); certbot sets up the HTTPS itself.

### Hydration
**What it is:** After the server sends finished HTML, the browser loads the page's JavaScript and React "attaches" to that HTML so buttons and menus start working, without drawing the page again.
**In this project:** Every page of `frontend/`: the HTML comes from the Worker, then React hydrates it (decision 030).

### HttpOnly cookie
**What it is:** A cookie the browser sends with requests but hides from page scripts, so a script injected into a page cannot steal it.
**In this project:** The admin login cookie (`cg.admin`) and the vote cookie. The Worker passes the admin cookie on without reading it. Decision 036.

### IIS (Internet Information Services)
**What it is:** Microsoft's web server on Windows. It starts the .NET app and passes requests to it; its settings for one site live in `web.config`.
**In this project:** SmarterASP.NET runs the API on IIS (decision 041); `src/CityGuide.Web/web.config` raises the upload size cap.

### InProcess / OutOfProcess (IIS hosting model)
**What it is:** Two ways IIS can run an ASP.NET Core app. InProcess: inside IIS's own worker (a bit faster, but on shared hosting only one such app fits). OutOfProcess: the app runs as its own program and IIS passes each request on to it.
**In this project:** City runs OutOfProcess on SmarterASP.NET, because the owner's Edu API already uses the InProcess slot (decision 046).

### In-memory database
**What it is:** A fake database that lives in the app's RAM and disappears when the app stops.
**In this project:** Used only in Development when `Database:InMemory=true` (decision 002).

### Install prompt (`beforeinstallprompt`)
**What it is:** A signal some browsers (Chrome, Edge, Samsung Internet) send to a page that can be installed like an app. The page can keep it and open the install window later, once, when the visitor clicks a button. iPhones do not have it.
**In this project:** `frontend/app/components/Install.tsx` (decision 057).

### ISR (Incremental Static Regeneration)
**What it is:** A page is prepared once and kept as a ready copy; when the copy gets old, visitors still get it while a new one is made in the background. Between a static file (never changes) and server rendering (made for every visit).
**In this project:** Not built. An idea for WhatsApp previews of place and property pages (`docs/future-idea.md`).

### JSON-LD (structured data)
**What it is:** A block of JSON in the page (`<script type="application/ld+json">`) that describes the page in schema.org vocabulary, such as "this is a LocalBusiness with this phone and these opening hours". Search engines read it; browsers never run it.
**In this project:** `Seo.PlaceJsonLd` on place pages and `Seo.WebSiteJsonLd` on the home page (decision 021).

### Load test
**What it is:** A program that pretends to be many visitors at once and measures how fast the site answers and how much CPU and RAM it uses.
**In this project:** Used on 2026-12-09 to compare the current Razor pages with a JSON API on one CPU core (500 simulated users; no code kept in the repo).

### Loader (React Router)
**What it is:** A function exported by a page file that runs on the server before the page is drawn and returns the data the page needs. The page component receives it as `loaderData`.
**In this project:** `frontend/app/routes/home.tsx` loads `/api/v1/home`; `root.tsx` loads the site settings for every page (decision 031).

### localStorage / sessionStorage
**What it is:** Small notes a site keeps inside the visitor's own browser. localStorage stays until it is cleared; sessionStorage disappears when the tab is closed. The server never sees them.
**In this project:** Remember when the install card was last shown, so it returns after 30 days (decision 057).

### Memory cache (IMemoryCache)
**What it is:** A key-value store inside the running app's RAM where entries expire after a set time and vanish on restart.
**In this project:** Holds an uploaded import file for 30 minutes between preview and confirm (decision 016).

### Middleware
**What it is:** A step every request passes through, in order, before reaching a page or endpoint (and the response on the way back). Each step can change the request, answer it itself, or pass it on.
**In this project:** `FrontendGate`, `SecurityHeadersMiddleware`, `BotFilterMiddleware`; the order is set in `Program.cs` (decisions 010, 027).

### Migration (EF Core)
**What it is:** A generated C# file describing one change to the database structure, applied in order when the app starts.
**In this project:** `Data/Migrations/*AddPlaceImportBatch*` adds `Places.ImportBatchId` (decision 018).

### Minimal API
**What it is:** ASP.NET Core's short way to write an HTTP endpoint as one function (`app.MapGet("/path", handler)`), with no controller class. Parameters are filled from the URL, query string or services automatically.
**In this project:** `Api/PublicApi.cs` (decision 027).

### noindex
**What it is:** A `<meta name="robots" content="noindex">` tag asking search engines not to list a page in results (visitors can still open it).
**In this project:** Admin, search, add-forms and district-filtered category lists (decision 021).

### Nonce (CSP)
**What it is:** A random value made fresh for every page response. The CSP header names it, and only `<script>` tags carrying the same value may run, so a script injected by an attacker (who cannot guess it) is blocked.
**In this project:** `frontend/app/entry.server.tsx` makes one per page and React Router puts it on its scripts (decision 040).

### Multipart form
**What it is:** The way a browser sends a form that includes files (photos): the body is split into parts, one per field or file.
**In this project:** The add place / add property pages send one to the Worker, which forwards it to the API (`frontend/app/lib/forms.server.ts`, `Api/FormsApi.cs`). Decision 035.

### Normalization (of names)
**What it is:** Reducing text to a standard form before comparing, so trivially different spellings match.
**In this project:** `PlaceImport.NameKey` ignores spaces, case, diacritics and the أ/إ/آ and ى/ي variants when matching categories, areas and duplicate names.

### NuGet package
**What it is:** A downloadable library for .NET projects, listed in the `.csproj` file.
**In this project:** EF Core, Identity, Npgsql, SkiaSharp and others; see the `.csproj` files (decision 001).

### Offer / Wanted (listing kind)
**What it is:** An offer is a property someone has to sell or rent. A wanted listing is a request: someone looking to buy or rent, with a maximum budget and a minimum size.
**In this project:** `Property.Kind` (decisions 053, 056). The properties page and home page show both kinds together; the filter on the properties page narrows to one kind. Global search shows offers only.

### OpenAPI
**What it is:** A standard JSON file that lists an API's addresses, parameters and response shapes. Tools can read it to generate client code, such as TypeScript types.
**In this project:** `/openapi/v1.json`, Development only (decision 028).

### Origin check
**What it is:** Browsers add an `Origin` header (the site the request came from) to every form post. The server can refuse posts from sites it does not know.
**In this project:** `Api/OriginGuard.cs` refuses state-changing API calls from any site not in `Cors:AllowedOrigins` (decision 048).

### p50 / p95 / p99 (response-time percentiles)
**What it is:** p95 = 95% of requests were faster than this time. p50 is the typical visitor, p99 the unlucky 1 in 100. Averages hide slow requests; percentiles show them.
**In this project:** Reported by the 2026-12-09 load test (see "Load test").

### Page filter
**What it is:** Code that runs before and after every Razor Page handler, so one rule can apply to many pages at once.
**In this project:** `FeaturePageFilter` returns 404 for pages of a switched-off feature (decision 003).

### Parameterised query
**What it is:** A database command where the values travel separately from the SQL text, so a value like `'; DROP TABLE x; --` is only ever data and can never change the command.
**In this project:** Entity Framework Core sends every value this way; the code has no hand-written SQL (decision 054).

### Pass-through (proxy)
**What it is:** When a server receives a request it does not handle itself, asks another server for the answer, and hands that answer back unchanged. The visitor only ever sees the first server's address.
**In this project:** The Worker forwards `/uploads/...`, `/site.webmanifest`, `/robots.txt` and `/sitemap.xml` to the .NET app (decision 033).

### pg_dump
**What it is:** PostgreSQL's built-in tool that writes the whole database out as a text file of SQL commands; replaying that file (with `psql`) rebuilds the database.
**In this project:** `deploy/backup-database.ps1` copies the SmarterASP.NET database to your PC in the compressed format, which `pg_restore` reads back (decision 044). `deploy/backup.sh` did the same nightly on a Linux server (decision 020).

### Preview token
**What it is:** A random key that stands for a file the server has checked but not yet saved. The visitor (or admin) confirms with the key instead of uploading the file twice; it expires, and works once.
**In this project:** The CSV import (`Api/AdminImportApi.cs`, decision 038): preview returns a token, confirm uses it within 30 minutes.

### Public bucket address (r2.dev)
**What it is:** The web address Cloudflare gives a bucket when you switch on "public access", like `https://pub-xxxx.r2.dev`. Anyone who knows a file's name can open it.
**In this project:** `R2__PublicBaseUrl`: photo links in the pages point here, and the page's CSP `img-src` lists it. Photo names are random, so they cannot be guessed.

### Rate limiting
**What it is:** Capping how many requests one visitor (here, one IP address) can make in a time window; extra requests get HTTP 429 "Too Many Requests".
**In this project:** `Services/RateLimits.cs` limits page views overall, the directory, search, admin login, the public forms and `/suggestions` (decisions 008 and 010). The numbers are configurable in `appsettings.json` under `RateLimits`.

### Recovery codes
**What it is:** Single-use backup codes that let you log in when you cannot reach your authenticator app. Each works once.
**In this project:** 10 are created when 2-step login is turned on and shown once (decision 019, `/admin/security`).

### Resource route (React Router)
**What it is:** A route with no page, only a loader or action that returns a raw response (a file, JSON, an image).
**In this project:** `routes/admin-import-template.tsx` serves the CSV template as a download (decision 038).

### Response compression (Brotli, gzip)
**What it is:** The server squeezes a text answer before sending it and the browser unpacks it, so less mobile data is used.
**In this project:** JSON answers of the public API, not of the admin API (`Program.cs`, decision 059).

### S3 API
**What it is:** The standard way programs talk to file storage (put, get, delete a file), first made by Amazon S3 and copied by R2 and many others.
**In this project:** `R2ImageFiles` uses the AWS SDK (`AWSSDK.S3`) against R2's S3-compatible address.

### SameSite (cookie setting)
**What it is:** Says whether a browser sends a cookie when the request comes from another website. `Strict`/`Lax`: mostly no. `None` (with `Secure`): yes, always.
**In this project:** The admin and vote cookies are `None` in production because pages and API are on different sites (decision 049); `Cookies:CrossSite` turns that off for local work.

### Shared secret
**What it is:** A long random password known only to two of your own programs, sent with each request to prove "this call is from my other program". Compared in constant time so attackers can't guess it letter by letter from response times.
**In this project:** `Frontend:Secret`, sent by the Cloudflare Worker in `X-Frontend-Key` (`Api/FrontendGate.cs`, decision 027).

### Smoke test
**What it is:** A quick run over the main pages of a running site to check nothing is obviously broken (pages answer, headers are set), before deeper testing.
**In this project:** `frontend/scripts/smoke.mjs`, run locally and after each deploy step (`docs/SWITCHOVER.md`).

### SPA (single-page app)
**What it is:** A site where the server sends an almost empty HTML page plus JavaScript, and the browser builds the page from API data. Fast after the first load, but search engines first see an empty page.
**In this project:** Being considered for a separate frontend; not suitable for the public SEO pages without SSR.

### SPA mode (single-page app)
**What it is:** The site is a set of plain files; the browser downloads the code and then loads each page's data itself, instead of a server building each page.
**In this project:** React Router with `ssr: false` (`frontend/react-router.config.ts`), routes use `clientLoader`/`clientAction` (decision 047).

### SQL injection
**What it is:** An attack where text typed into a field is treated as part of a database command, letting the attacker read or change other data.
**In this project:** Not possible through our code, because of parameterised queries; `InjectionTests` checks it with real attack strings.

### SSR (server-side rendering)
**What it is:** The full HTML page is built before it reaches the browser, so visitors and Google see content immediately. Razor Pages does this on our server; frameworks like React Router or Astro can do it on Cloudflare instead.
**In this project:** The current site is SSR (Razor Pages); the separate-frontend plan would move SSR to Cloudflare Workers.

### systemd timer
**What it is:** Linux's built-in scheduler: a `.timer` file starts a matching `.service` at set times. Unlike cron, `Persistent=true` makes it run once after boot if the server was off at the scheduled time.
**In this project:** `deploy/cityguide-backup.timer` starts the nightly backup (decision 020).

### Target framework
**What it is:** The .NET version a project is built to run on (for example `net10.0`).
**In this project:** Set in each `.csproj` file (decision 001).

### TOTP (time-based one-time password)
**What it is:** The 6-digit code an authenticator app shows, recomputed every 30 seconds from a secret key shared once (by QR code) and the current time. Server and phone both compute it, so nothing is sent to your phone.
**In this project:** Admin 2-step login; the phone's clock must be correct (decision 019).

### Web Deploy (msdeploy)
**What it is:** Microsoft's tool for copying a website to an IIS server. It compares the two sides and copies only what changed, and rules can tell it never to delete or overwrite certain files.
**In this project:** `deploy/deploy-api.ps1` uses it to upload the API to SmarterASP.NET without touching the server's settings, photos or keys (decision 043).

### Worker (Cloudflare) and Wrangler
**What it is:** A Worker is a small program that runs on Cloudflare's servers worldwide, close to each visitor, and answers web requests. Wrangler is Cloudflare's command-line tool to run, configure and upload Workers.
**In this project:** `frontend/` is one Worker (`cityguide-frontend`), configured in `frontend/wrangler.jsonc` (decisions 026, 030).

### Worker route (Cloudflare)
**What it is:** A rule "requests to `example.com/*` go to this Worker" on a domain that is already on Cloudflare. Deleting the route sends requests back to the normal server within seconds.
**In this project:** How the site switches to the new frontend, and how to roll back (decision 042, `frontend/wrangler.jsonc`).

### Uptime monitor
**What it is:** An outside service that calls your site every few minutes and emails or messages you when it stops answering.
**In this project:** Pointed at `/healthz`; setup steps are in `docs/SECURITY.md`.

### Turnstile (Cloudflare)
**What it is:** Cloudflare's "are you human?" check for forms. The visitor's browser gets a one-time token; the server asks Cloudflare whether the token is valid.
**In this project:** The Worker shows the widget (`components/Turnstile.tsx`) and passes the token to the API, which verifies it (`Services/Turnstile.cs`). Without keys configured the check passes (local development). Decision 034.

### User-Agent
**What it is:** A request header where the browser or program names itself (for example `Mozilla/5.0 ... Chrome` or `python-requests/2.31`). Easy to fake, so it only catches lazy bots.
**In this project:** `BotFilterMiddleware` rejects empty or default scraper-library values and always allows search engines and WhatsApp previews (decision 010).

### Vite
**What it is:** The tool that runs the frontend during development (live reload when you save) and bundles it for production. React Router and Cloudflare plug into it.
**In this project:** `frontend/vite.config.ts`; `npm run dev` and `npm run build` (decision 030).

### Web app manifest
**What it is:** A small JSON file (`/site.webmanifest`) that tells a phone how to treat the site when added to the home screen: name, icons, colours, and whether to open without the browser bar (`display: standalone`).
**In this project:** Generated by `Program.cs` so the name follows the city name set in `/admin/settings` (decision 021).

### X-Forwarded-For
**What it is:** A request header in which a proxy (nginx, Cloudflare) writes the visitor's real IP address. Anyone can send it too, so an app must only believe it when a trusted proxy in front sets it.
**In this project:** Believed behind nginx; ignored on SmarterASP.NET (`ReverseProxy:TrustForwardedHeaders=false`, decision 041). The browser calls the API directly now, so the connection address is used (decisions 048).

### XSS (cross-site scripting)
**What it is:** An attack where text typed into a field is shown on a page as real HTML or script, so it runs in other visitors' browsers (stealing logins, for example).
**In this project:** React shows all text as text; the API's JSON escapes `<`; the page's Content-Security-Policy also blocks scripts that are not ours (decisions 047, 054).
