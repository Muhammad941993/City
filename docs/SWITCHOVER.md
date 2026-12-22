# Switch-over runbook: Cloudflare Worker (pages) + SmarterASP.NET (API and database)

> ## UPDATE 2026-12-18: the pages are now static files on Cloudflare Pages (decisions 047–049)
>
> The Worker, the `FRONTEND_KEY` secret and `-SetKey` are **gone**. Where the steps below say "Worker", read "Pages site",
> and ignore everything about `Frontend__Secret`, `FRONTEND_KEY`, `X-Frontend-Key`, `X-Visitor-IP`, `DEPLOY_WORKERS_DEV_URL`
> and Worker routes. The current way:
>
> 1. **API first.** In `.env.smarter` set `Cors__AllowedOrigins__0=https://cityguide-web.pages.dev` (add `__1` for your own domain
>    later) and `Site__BaseUrl` to the same address; remove `Frontend__Secret`. Then `.\deploy\deploy-api.ps1 -SkipTests`.
>    (The old Worker `cityguide-frontend` stops working with this API: it no longer sends a key the API understands. Deploy the
>    pages right after.)
> 2. **Create the Pages project once** (classic Pages, like Edu): `cd frontend; npx wrangler pages project create cityguide-web --production-branch main`.
>    `DEPLOY_PAGES_PROJECT=cityguide-web` is already in `.env.smarter`. Cloudflare sign-in: `CLOUDFLARE_API_TOKEN` with
>    *Account → Cloudflare Pages → Edit*, plus `CLOUDFLARE_ACCOUNT_ID` (or `npx wrangler login`).
> 3. **Pages:** `.\deploy\deploy-frontend.ps1`: type check, tests, build (the API address is baked in), upload, smoke test
>    (pages files, then the API as a browser sees it: CORS, refused foreign POST, rate limit with `--rate`).
> 4. Turnstile → Hostnames: add `cityguide-web.pages.dev`.
> 5. `Frontend__ApiOnly=true` (set on 2026-12-22, decision 058): the API host answers only the API; the old pages and their
>    `/admin/login` answer 404. The admin is only at the Pages address. The smoke test checks it.
> 6. When it works, **delete the old Worker** `cityguide-frontend` in the Cloudflare dashboard (Workers & Pages).
>
> Known limits: admin login does **not** work in Safari/iPhone until the site has its own domain (cross-site cookies are blocked
> there; Chrome and Edge work). Check once after the first deploy that two different networks get separate rate-limit buckets
> (IIS OutOfProcess should pass each visitor's real address; if everyone shares one bucket, tell me).
> The custom-domain switch (step 6 below) is now: add the domain to the Pages project in the dashboard (Custom domains).

> ## Photos in Cloudflare R2 (decision 051) and timed properties (052)
>
> Until you do this, photos stay on the server disk (`Images__Storage=disk`). To move to R2:
>
> 1. Cloudflare dashboard → **R2 Object Storage**. (A payment method must be on the account; the first 10 GB are free.) → **Create bucket**, name `cityguide-photos`, location automatic.
> 2. Open the bucket → **Settings** → **Public access** → **R2.dev subdomain** → **Allow Access**, type the word it asks for. Copy the address, like `https://pub-1234abcd.r2.dev`. (Free and fine to start; for a busy site, connect your own domain here later.)
> 3. R2 overview → **Manage API tokens** → **Create API token** → permission **Object Read & Write**, apply to **specific bucket** `cityguide-photos` → create. Copy the **Access Key ID** and **Secret Access Key** now (the secret is shown once). The **Account ID** is on the R2 overview page.
> 4. In `.env.smarter` set: `Images__Storage=r2`, `R2__AccountId`, `R2__AccessKey`, `R2__SecretKey`, `R2__Bucket=cityguide-photos`, `R2__PublicBaseUrl=https://pub-1234abcd.r2.dev` (no slash at the end).
> 5. Deploy the API first, then the pages (the pages' security policy must allow the bucket address):
>    `.\deploy\deploy-api.ps1 -SkipTests` then `.\deploy\deploy-frontend.ps1`.
> 6. Test: add a property with a photo; the photo must appear in the bucket (R2 → bucket → Objects) and on the page. Delete the property in the admin: both files (`...webp` and `..._t.webp`) disappear from the bucket.
>
> **Timed properties:** the admin chooses the days when approving (default 14, change it at /admin/settings), and each property has "الحذف التلقائي" (on by default). Every 12 hours the server deletes ended properties and their photos for good. **Run `.\deploy\backup-database.ps1` before the first expiry**, since deletion cannot be undone. Photos per property (default 5) is also set at /admin/settings.

Phase 5 of `docs/frontend-plan.md`. After this, visitors open `example.com`, which is answered by the **Cloudflare Worker**
(the React pages). The Worker gets its data from the **.NET API at `api.example.com` on SmarterASP.NET**, and the API uses
a **PostgreSQL database on SmarterASP.NET** too, which starts empty. Decisions 039 to 045 explain the choices.

```
Visitor ─> example.com  (Cloudflare Worker, route example.com/*)
              │  server-to-server: X-Frontend-Key + X-Visitor-IP
              ▼
           api.example.com  (Cloudflare proxy, orange cloud) ─> SmarterASP.NET (IIS, .NET API)
                                                                   ▼
                                                                SmarterASP.NET PostgreSQL (same data center)
```

The old site and its Azure database are not touched. They keep running until the switch in step 6, which makes
rollback simple.

**How to use it:** do the steps in order. Each step ends with a **Check**, and you don't continue until it passes.
Replace `example.com` with your domain everywhere. Commands run in PowerShell in the project folder.
SmarterASP.NET's panel changes now and then: if a menu name doesn't match, look for the nearest one, or ask their support.

## One file holds everything: `.env.smarter` (decision 045)

All settings and secrets live in **one file on your PC**, `.env.smarter` in the project root. Git ignores it.

```powershell
Copy-Item deploy\env.smarter.example .env.smarter
```

```powershell
notepad .env.smarter
```

- Lines with `__` (like `ConnectionStrings__Default`) are the API's settings. `deploy-api.ps1` writes them into the
  server's `web.config` on **every** deploy, so nothing is uploaded by hand and a deploy can never lose them.
- Lines starting `DEPLOY_` and `CLOUDFLARE_` are for the scripts only.
- **Keep a copy in your password manager.** If this PC is lost, that copy is how you deploy again.
- Never paste its values in a chat, and never commit it.

## No domain yet?

You can deploy and test everything on free addresses first, and do step 6 (the switch) once you've bought a domain:

- `DEPLOY_API_URL`: the site's free `https://…itempurl.com` address. No DNS record is needed.
- `DEPLOY_DOMAIN`: empty. `DEPLOY_LIVE`: `false`.
- `Site__BaseUrl`: empty for the first API deploy. After the first frontend deploy, set it to the `workers.dev` address,
  then run `.\deploy\deploy-api.ps1 -SkipTests` once more, so sitemap and search links point to the pages.
- Turnstile: both keys may stay empty while testing (the forms then have no spam check).
- Skip step 4.1 to 4.4 (DNS and certificate for `api.`). Do them when you have the domain.

## The scripts (decisions 043, 045)

| Script | What it does |
|---|---|
| `.\deploy\deploy-api.ps1` | .NET tests → publish → writes the settings into `web.config` → **Web Deploy** upload (only changed files; never touches `App_Data` or `logs`) → waits until `/healthz` says `ok` → removes the publish folder (it held the secrets). Options: `-WhatIf` (list changes, upload nothing), `-PublishOnly`, `-SkipTests`. |
| `.\deploy\deploy-frontend.ps1` | type check + frontend tests → build → `wrangler deploy` (with `DEPLOY_API_URL`, and the route to your domain once `DEPLOY_LIVE=true`) → smoke test. Options: `-SetKey` (stores `Frontend__Secret` as the Worker's secret), `-DryRun`, `-SkipTests`, `-SkipSmoke`. |
| `.\deploy\backup-database.ps1` | Copies the whole database to `backups\cityguide-DATE.dump` on your PC (see "Backups"). |

If Windows refuses to run scripts ("running scripts is disabled"), run them like this:

```powershell
powershell -ExecutionPolicy Bypass -File deploy\deploy-api.ps1
```

---

## 0. Before you start

- **Frontend key:** run this and put the 64 characters it prints into `Frontend__Secret`:

```powershell
-join ((1..32) | % { '{0:x2}' -f (Get-Random -Max 256) })
```

- **Admin:** your email and a **new** long password (12+ characters) into `Admin__Email` and `Admin__Password`. On its
  first start the app creates this account in the empty database.
- **Turnstile:** Cloudflare → Turnstile → your widget: the site key and secret key into `Turnstile__SiteKey` and
  `Turnstile__SecretKey`. Under **Hostnames**, keep your domain.
- **Your places list:** the spreadsheet of real places, for `/admin/import` in step 4b (the new database starts empty).
- **For backups:** the free PostgreSQL **command-line tools** on your PC (postgresql.org, Windows installer, tick only
  "Command Line Tools"), with a version at least as new as SmarterASP.NET's PostgreSQL.

## 1. SmarterASP.NET: the site and the database

1. **Check your plan** has room for one more website and one PostgreSQL database.
2. **Websites → Add site:** .NET **ASP.NET Core 10** (or "No Managed Code"), app pool **64-bit** if you can choose.
   If no ASP.NET Core 10 is offered, set `DEPLOY_SELF_CONTAINED=true` (the build then brings its own .NET).
3. Note the site's **free address** (`…itempurl.com`). **Does it open with `https://`?** If yes, put it in
   `DEPLOY_API_URL` for now. If not, you'll use `https://api.example.com` after step 4.
4. **Site → Web Deploy:** turn it on, **download the `.PublishSettings` file** and save it **outside** the project
   folder (for example `C:\Users\YOU\secrets\cityguide.PublishSettings`). Put that path in `DEPLOY_PUBLISH_SETTINGS`
   and the Web Deploy password in `DEPLOY_WEBDEPLOY_PASSWORD`.
5. **Site → Domains / Bindings:** add `api.example.com`. Note the site's **IP address**.
6. **Databases → PostgreSQL:** create a database and its user with a **new strong password**. Turn on **remote access**
   if the panel has it (the backup script connects from your PC). Put host, port, database, user and password into
   `ConnectionStrings__Default`.

You don't create any folders: the app makes `App_Data\uploads` (photos) and `App_Data\keys` (login keys) itself.

**Check:** every line in `.env.smarter` that you can fill by now has a real value.

## 2. Fill in the rest of `.env.smarter`

- `Site__BaseUrl=https://example.com`: the **main** domain, not `api.`. The sitemap and canonical links use it.
- `Site__CityName` and `Site__WhatsApp` (you can change both later in `/admin/settings`).
- `DEPLOY_DOMAIN=example.com`
- Leave `Frontend__ApiOnly=false`, `ReverseProxy__TrustForwardedHeaders=false` and `DEPLOY_LIVE=false`.

## 3. The first upload of the API

First a test run that connects and lists what would change, uploading nothing:

```powershell
.\deploy\deploy-api.ps1 -WhatIf
```

Then the real upload:

```powershell
.\deploy\deploy-api.ps1
```

On its first start the app creates the tables, the categories, placeholder districts and your admin account.

**Check:** it ends with "the API is up and reaches the database". If it says `unavailable`, the app can't reach the
database: compare `ConnectionStrings__Default` with the panel's database page. If the app doesn't start at all, look in
`logs\` in the SmarterASP.NET File Manager.

(If `DEPLOY_API_URL` is still empty because the free address has no https, the last check fails. Do step 4.1 to 4.3,
set `DEPLOY_API_URL=https://api.example.com`, and run the script again.)

## 4. Cloudflare: the API address, then the Worker on its test address

1. **DNS** → add `A` record `api` → the IP from step 1.5, **DNS only (grey cloud)** for now.
2. SmarterASP.NET panel → **SSL** → issue the free **Let's Encrypt** certificate for `api.example.com`.
3. Back in Cloudflare, switch the `api` record to **Proxied (orange cloud)**. Under **SSL/TLS**, the mode must be
   **Full (strict)**. If it's *Flexible* now, ask before changing it: the old site may depend on it.
4. Set `DEPLOY_API_URL=https://api.example.com` in `.env.smarter`.
5. **Cloudflare sign-in for the scripts:** either a token or a login.
   - **Token (recommended):** My Profile → API Tokens → Create Token → Custom, with **Account → Workers Scripts →
     Edit** and **Zone → Workers Routes → Edit** for your domain only. Put it in `CLOUDFLARE_API_TOKEN`, and your
     Account ID in `CLOUDFLARE_ACCOUNT_ID`.
   - **Or:** `cd frontend; npx wrangler login; cd ..`. This asks for much wider access.
6. Deploy the Worker and store the key (read from `Frontend__Secret`, never shown):

```powershell
.\deploy\deploy-frontend.ps1 -SetKey
```

7. It prints the test address, like `https://cityguide-frontend.YOURNAME.workers.dev`. Put it in
   `DEPLOY_WORKERS_DEV_URL`, and add that host in **Turnstile → Hostnames** for now.

**Check:** deploy again so the smoke test runs. Every line must say PASS:

```powershell
.\deploy\deploy-frontend.ps1
```

## 4b. First login and content (on the test address, before the switch)

The new database is empty, so fill it before visitors see it. Do this on the `workers.dev` address:

1. `/admin/login`: log in with `Admin__Email` and `Admin__Password`.
2. `/admin/security`: turn on 2-step login (scan the QR code) and **save the 10 recovery codes** somewhere safe.
3. `/admin/settings`: city name and WhatsApp number. Choose whether Properties, Photos and Suggestions are on.
4. `/admin/taxonomy`: replace the placeholder districts with the real ones, and adjust categories if needed.
5. `/admin/import`: download the template, fill in the places, upload, read the preview, confirm.
6. **Take the admin password off the server:** empty `Admin__Password` in `.env.smarter`, then:

```powershell
.\deploy\deploy-api.ps1 -SkipTests
```

7. First backup:

```powershell
.\deploy\backup-database.ps1
```

**Check:** on your phone, open the `workers.dev` address: browse, search, open a place, and try the call and WhatsApp
buttons. Logging in to `/admin` asks for the 6-digit code. Send one test suggestion, then delete it in `/admin/suggestions`.

## 5. Rate limits (who protects what)

| Layer | What it does | Where it's set |
|---|---|---|
| Cloudflare WAF rate limiting rule | First line, before the Worker even runs: blocks one address that hammers `/search` or `/directory`. | Dashboard → Security → WAF → **Rate limiting rules**: if *URI Path starts with* `/search` **or** `/directory`, 30 requests per 10 seconds per IP → **Block** for 10 seconds. (The free plan allows one rule.) |
| Cloudflare Bot Fight Mode | Turns away known bad bots. | Security → Bots. |
| .NET API (per visitor) | The real limits: 100 requests per minute overall, search 20 per minute, directory 40, forms 10 per hour, login 8 per 10 minutes. The Worker sends the visitor's address with the key, so each visitor has their own bucket (tested). | `RateLimits` in `appsettings.json`. To change one, add a line like `RateLimits__SearchPerMinute=30` to `.env.smarter` and deploy the API. |
| Worker site-info cache | Each page costs **one** API call, not two, so visitors sharing one mobile IP don't hit the limit twice as fast (decision 039). | `frontend/app/lib/site-cache.ts` |
| API key gate | Calls without the frontend key get 403, so nobody can bypass the Worker to copy the directory. | `Frontend__Secret` |

## 6. The switch

1. Cloudflare → DNS: the main domain (`example.com`, and `www` if you use it) must have a **Proxied (orange)** record.
   It has one already if the current site runs behind Cloudflare.
2. Set `DEPLOY_LIVE=true` and `Frontend__ApiOnly=true` in `.env.smarter`. Then deploy both:

```powershell
.\deploy\deploy-api.ps1 -SkipTests
```

```powershell
.\deploy\deploy-frontend.ps1
```

   From now on `example.com` is answered by the Worker, and the API host answers only the API, photos, sitemap,
   robots.txt, manifest and `/healthz`.
3. Cloudflare → Turnstile → Hostnames: remove the `workers.dev` host, and keep `example.com`.
4. Cloudflare → Security: turn on **Bot Fight Mode** and add the rate limiting rule from step 5.

**Check:** the smoke test at the end of the frontend deploy passes, including "the old Razor pages are not served on
the API host". To test the rate limit as well (it blocks your own address for about a minute):

```powershell
cd frontend; node scripts/smoke.mjs https://example.com https://api.example.com --rate --api-only; cd ..
```

## 7. After the switch (first days)

- **Uptime monitor** (UptimeRobot or similar, free): `https://example.com/` and `https://api.example.com/healthz`
  every 5 minutes. The pings also keep the IIS app awake, so the first visitor after a quiet night isn't slow and the
  nightly expiry job keeps running.
- **Search Console:** submit `https://example.com/sitemap.xml` again, and use *URL inspection* on a place page.
- **Rich Results Test:** one place page must show a "Local business".
- **Speed on a real phone:** open the site on mobile data. Pages should appear in about 1 to 2 seconds.
- **Workers CPU time:** Cloudflare → Workers → cityguide-frontend → **Metrics**. The free plan allows 10 ms of CPU per
  request. If you see "Exceeded CPU" errors, the Workers Paid plan (5 USD/month) lifts the limit. That's a cost
  decision, so decide it then.

## Backups (decision 044)

The database lives on shared hosting, so keep your own copies:

- **Every week**, and **before every API deploy that changes the database** (a new migration):

```powershell
.\deploy\backup-database.ps1
```

  It reads the database login from `ConnectionStrings__Default` and writes `backups\cityguide-DATE.dump`. Git ignores
  that folder. Copy the file somewhere else too (cloud drive, USB disk).
- **Photos** are files in `App_Data\uploads` on the server, not in the database. Download that folder now and then
  (File Manager → zip and download). They move to Cloudflare storage in a later deploy.
- Check whether your SmarterASP.NET plan includes automatic backups (control panel → Backup), and turn them on if it does.
- **Test a restore once:** create a second, empty database in the panel and restore into it with the `pg_restore` line
  at the top of `deploy\backup-database.ps1`, then delete that test database.

## Rollback (if something is badly wrong)

1. Cloudflare → Workers → cityguide-frontend → **Settings → Domains & Routes**: delete the `example.com/*` route, and
   set `DEPLOY_LIVE=false` in `.env.smarter` so the next deploy doesn't add it back. The main domain goes back to
   whatever served it before, within seconds.
2. The old site and its Azure database were never touched, so they work as before. Changes made on the new site
   meanwhile (new places, suggestions) are only in the new database.

## Later (after a quiet week)

- **Azure:** the old database (`cityguidedb`) is no longer used. Stop it in the Azure Portal so it costs nothing.
  Delete it only after a month without problems, because deleting can't be undone.
- **Photos to Cloudflare storage (R2):** planned for the next deploy, so photos no longer live on the shared server.
- Remove the Razor pages from the code. The API keeps `/healthz`. This is a large deletion, so it's done as its own
  change, and you confirm it first.
- The Linux/nginx files (`docs/LAUNCH.md`, `deploy/nginx.conf`, the systemd and backup files) are only for a Linux
  server. They stay in the repo in case you ever move to one.

## Changing the frontend key later

1. Put a new key (step 0) in `Frontend__Secret`.
2. Deploy both, straight after each other:

```powershell
.\deploy\deploy-api.ps1 -SkipTests
```

```powershell
.\deploy\deploy-frontend.ps1 -SetKey -SkipTests
```

Between the two deploys the pages show an error for a minute, so do it at a quiet time.
