# دليل المدينة — City Guide

A local Arabic (RTL) website for one city, built for mobile first. It has these parts:

- **Directory (أرقام وخدمات):** shops, services and emergency numbers by category, with Call and WhatsApp buttons, opening hours and an "open now" status. Visitors can search, narrow the search by category, and page through results.
- **Suggestions (اقترح ميزة):** visitors suggest features and vote on the ones the admin has published.
- **Real estate (عقارات):** listings for sale and rent, each marked owner (مالك) or broker (سمسار), with filters, a photo gallery and a ready-made WhatsApp message. **Off by default**: turn it on at `/admin/settings` when you are ready.

Visitors submit places and listings without an account. Nothing is shown until the admin approves it from `/admin`.

Admin can switch features on and off, and change the city name and the site's WhatsApp number, at `/admin/settings` (no deploy needed). **Photos are also off by default** (see `docs/decisions.md`, entries 003 and 004).

## Stack

| Part | Choice |
|---|---|
| Web | ASP.NET Core 10 Razor Pages (pages are rendered on the server, which helps SEO) |
| Database | PostgreSQL with EF Core (Npgsql) |
| Images | SkiaSharp: re-encoded to WebP (1280px plus a 480px thumbnail), EXIF data removed |
| Admin login | ASP.NET Identity (only the admin has an account) |
| Spam protection | Cloudflare Turnstile (optional; turned off when no keys are set) |
| Abuse protection | Per-IP rate limits, bot filter, security headers (see `docs/SECURITY.md`) |
| UI | Hand-written CSS, no framework. Plain JS that only adds enhancements |

## Project layout

```
src/CityGuide.Web/
  Domain/      entities, enums, listing rules, opening hours, phone helpers
  Data/        AppDbContext, migrations, seeder (categories, placeholder districts, emergency numbers, admin user), dev-only DemoData
  Api/         JSON API for the separate frontend (/api/v1), frontend key check, response shapes
  Services/    search/filtering, image store, moderation, feature switches, site settings, suggestions, rate limits, security middleware, Turnstile
  Pages/       public pages + Admin/ (review queue, action log, places, bulk import, properties, categories & districts, suggestions, settings, 2-step login)
tests/CityGuide.Tests/   xUnit tests (rules, search, moderation, images, security, paging, suggestions, place import, 2-step login)
frontend/    new React Router + TypeScript frontend for Cloudflare Workers (decision 026); see frontend/README.md
deploy/      systemd units (app, nightly backup), backup script, nginx config, environment file example
docs/        decisions.md (why things are the way they are), glossary.md, SECURITY.md (launch checklist)
```

## Run locally

Requires the **.NET 10 SDK**.

**With PostgreSQL** (the real setup): have PostgreSQL on localhost with user/password `postgres` (see `appsettings.Development.json`), then:

```bash
dotnet run --project src/CityGuide.Web
# → http://localhost:5172   admin: /admin  (admin@local.test / ChangeMe-2026, from appsettings.Development.json)
```

**Without PostgreSQL** (quick look at the pages; data is lost on every restart, development only):

```bash
cd src/CityGuide.Web
Database__InMemory=true ASPNETCORE_ENVIRONMENT=Development dotnet run --no-launch-profile
# add Database__SeedDemo=true for 4 extra sections with 60 test places each
```

```bash
dotnet test        # the tests use the in-memory database; they do not need PostgreSQL
```

With PostgreSQL the database is created and migrated automatically on startup. To add a migration after changing the model:

```bash
dotnet tool restore
dotnet ef migrations add <Name> -p src/CityGuide.Web -o Data/Migrations
```

## Deploy (small Linux VPS)

For a first launch follow **`docs/LAUNCH.md`**: the numbered, copy-paste runbook (server, database, HTTPS, Cloudflare, backups, first login, go-live checklist). **`docs/SECURITY.md`** has the reasons and the longer checklist. The short list below is only an overview.

1. Install the **ASP.NET Core 10 runtime** ([install guide](https://learn.microsoft.com/dotnet/core/install/linux)), PostgreSQL and nginx. Create a `cityguide` database and user.
2. `dotnet publish src/CityGuide.Web -c Release -o /opt/cityguide/app`
3. Copy `deploy/cityguide.env.example` to `/opt/cityguide/cityguide.env` (`chmod 600`) and fill it in. In production the app **refuses to start** if `Admin__Password` is shorter than 12 characters or still says `ChangeMe`.
4. Install `deploy/cityguide.service` (systemd) and `deploy/nginx.conf`, then run `certbot --nginx` for HTTPS.
5. Set `Site__BaseUrl` to the real domain so share previews (Open Graph) and `sitemap.xml` use it.
6. Start the service, log in at `/admin/login`, and open **الإعدادات** (`/admin/settings`) to set the city name, the WhatsApp number and which features are on. Edit the districts at `/admin/taxonomy`.

Back up the database every day (and `/opt/cityguide/uploads` once photos are turned on).

**First start:** the app creates all tables itself. On a brand-new database the log shows one `Failed executing DbCommand ... __EFMigrationsHistory` line right before `Applying migration ...`; that is normal (EF checks for its history table before creating it). Later starts say `No migrations were applied`. The HSTS header lasts 30 days at first; once HTTPS is confirmed to work you can raise it.

## Still to decide

- The official list of districts: the seeder adds placeholders, which the admin edits at `/admin/taxonomy`.
- City name and the site's WhatsApp number: set at `/admin/settings` (the `Site__CityName` and `Site__WhatsApp` environment values are only the starting defaults).
- Where photos will be stored when they are turned on (the server disk, or object storage such as Cloudflare R2).

## Main URLs

| URL | Page |
|---|---|
| `/` | Home: search, category icons, emergency numbers (and newest listings when properties are on) |
| `/directory`, `/directory/{slug}` | Categories, then one category with sub-category and district filters, 15 places per page |
| `/places/{id}`, `/places/add` | Place page (with a "report an error" form), add a place or suggest an edit |
| `/search?q=&cat=` | Results with category chips and counts, 15 per page |
| `/suggestions` | Poll: suggest a feature, vote on published suggestions |
| `/properties`, `/properties/{id}`, `/properties/add` | Listings (only when the Properties feature is on) |
| `/admin` | Review queue, visitor reports, stats |
| `/admin/places`, `/admin/properties`, `/admin/taxonomy` | Manage places, listings, categories and districts |
| `/admin/suggestions`, `/admin/settings` | Moderate suggestions; city name, WhatsApp number, feature switches |
