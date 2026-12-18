# Switch-over runbook: Cloudflare Worker (pages) + SmarterASP.NET (API)

Phase 5 of `docs/frontend-plan.md`. After this, visitors open `example.com`, which is answered by the **Cloudflare Worker**
(the React pages). The Worker gets its data from the **.NET API at `api.example.com` on SmarterASP.NET**, and the API uses
a **PostgreSQL database on SmarterASP.NET** too, which starts empty. Decisions 039 to 044 explain the choices.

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
Text in `CAPITALS` is yours to fill in. Replace `example.com` with your domain everywhere. Commands marked
*(your PC)* run in PowerShell in the project folder.

SmarterASP.NET's control panel changes now and then. If a menu name here doesn't match, look for the nearest equivalent,
or ask their support with the sentence in quotes.

## The two deploy scripts (decision 043)

Uploads are done by two PowerShell scripts you run from the project folder. Each one runs the tests first, stops at the
first problem, and checks the result at the end.

| Script | What it does |
|---|---|
| `.\deploy\deploy-api.ps1` | .NET tests → publish → **Web Deploy** upload to SmarterASP.NET (only changed files; never touches `appsettings.Production.json`, `App_Data` or `logs`) → waits until `api.../healthz` says `ok`. Options: `-WhatIf` (list changes, upload nothing), `-PublishOnly`, `-SkipTests`. |
| `.\deploy\deploy-frontend.ps1` | type check + frontend tests → build → `wrangler deploy` (with your `ApiUrl`, and the route to your domain once `"Live": true`) → smoke test. Options: `-SetKey` (store the frontend key as the Worker secret), `-DryRun`, `-SkipTests`, `-SkipSmoke`. |
| `.\deploy\backup-database.ps1` | Copies the whole database to `backups\cityguide-DATE.dump` on your PC (see "Backups" below). |

One-time setup *(your PC)*:

```powershell
Copy-Item deploy\deploy.settings.example.json deploy\deploy.settings.json
```

Fill in `deploy\deploy.settings.json`. It holds addresses and user names only, never passwords, and git ignores it.
The Web Deploy password is asked for each time you run the API script.

If Windows refuses to run scripts ("running scripts is disabled"), run them this way instead:

```powershell
powershell -ExecutionPolicy Bypass -File deploy\deploy-api.ps1
```

---

## 0. Before you start (once)

| You need | Where |
|---|---|
| Frontend key | *(your PC)* `-join ((1..32) | % { '{0:x2}' -f (Get-Random -Max 256) })` prints 64 hex characters. Save it in your password manager. It goes in exactly two places: the API settings (step 2) and the Worker secret (step 4). |
| Admin password | A new long password (12+ characters) for the admin account the app creates in the empty database. Save it in your password manager. |
| Turnstile keys | Cloudflare → Turnstile → your widget (site key + secret key). |
| Your places list | The spreadsheet of real places, in the template from `/admin/import`. You import it in step 4b, because the new database starts empty. |
| PostgreSQL tools (for backups) | The free PostgreSQL **command-line tools** on your PC, for `backup-database.ps1`. Install them from postgresql.org (Windows installer, tick only "Command Line Tools"), with a version at least as new as SmarterASP.NET's PostgreSQL. |

## 1. SmarterASP.NET: the site for the API

1. Control panel → **Websites** → create a site (or use the one you have) for the API.
2. Open the site's settings and check which **.NET / ASP.NET Core version** it supports.
   - It lists **.NET 10**: use the normal publish in step 3.
   - It doesn't: use the *self-contained* publish in step 3, which brings its own .NET 10 and works anyway.
3. **Domain / bindings:** add `api.example.com` to the site. Note the site's **IP address** shown in the panel.
4. **File Manager:** in the site root, create `App_Data\uploads` and `App_Data\keys`. Use the panel's **permissions**
   option to give the site **write** access to `App_Data` (ask support for "write permission for the application
   pool on App_Data" if you can't find it). Note the full path of the site root, like `h:\root\home\USER\www\SITE`.
5. **Databases → PostgreSQL:** create a database and its user. Note the **server name (host)**, **port**, **database
   name**, **user** and **password**. Put host, port, name and user under `Database` in `deploy\deploy.settings.json`
   (never the password). If the panel has a "remote access" switch for the database, turn it on: the backup script
   connects from your PC.

**Check:** the site exists, `api.example.com` is bound to it, `App_Data` is writable, and the database exists.

## 2. Settings file on the server (secrets live only here)

1. Copy `deploy/smarterasp/appsettings.Production.example.json` to a new file named `appsettings.Production.json` on
   your PC, **outside the project folder**.
2. Fill it in:
   - `ConnectionStrings:Default`: the host, port, database, user and password from step 1.5.
   - `Site:BaseUrl`: `https://example.com`, the **main** domain, not the `api.` one. The sitemap and the canonical
     links use this address.
   - `Images:UploadPath` and `DataProtection:KeysPath`: the full paths of the two folders from step 1.
     Double every backslash (`\\`) in JSON.
   - `Turnstile`: both keys.
   - `Frontend:Secret`: the frontend key from step 0. Leave `ApiOnly` **false** for now.
   - `ReverseProxy:TrustForwardedHeaders`: keep **false** (nothing in front of IIS sets that header).
   - `Admin:Email` and `Admin:Password`: your email and the new admin password from step 0. On its first start the
     app creates this account in the empty database. It refuses to start while the password still says `CHANGE_ME`.
3. Upload it to the **site root** with File Manager.

## 3. The first upload of the API

On its first start the app creates the tables, the categories, placeholder districts and your admin account by itself.

1. SmarterASP.NET control panel → your site → **Web Deploy**: turn it on and note the **service URL**, **site name**
   and **user name**. Put them under `SmarterAsp` in `deploy\deploy.settings.json`, and set `ApiUrl`.
   If the site has no .NET 10 (step 1.2), set `"SelfContained": true`.
2. *(your PC)* first a test run that lists what would change and uploads nothing:

```powershell
.\deploy\deploy-api.ps1 -WhatIf
```

   Then the real upload:

```powershell
.\deploy\deploy-api.ps1
```

   It ends with "the API is up and reaches the database". Before the `api` DNS record exists (step 4) that last check
   can't succeed yet. Then run it again after step 4, or check the address the panel gives you for the site.

**Check:** `http://api.example.com/healthz` shows `ok`. If it shows `unavailable`, the app can't reach the database:
re-check the connection string from step 2 against the panel's database page.
If the site doesn't start, set `stdoutLogEnabled="true"` in the server's `web.config`, load the page once, read
`logs\stdout_*.log`, then set it back to `false`.

## 4. Cloudflare: the API address, then the Worker on its test address

1. **DNS** → add `A` record `api` → the SmarterASP IP from step 1.3, **DNS only (grey cloud)** for now.
2. SmarterASP panel → **SSL** → issue the free **Let's Encrypt** certificate for `api.example.com`.
3. Back in Cloudflare, switch the `api` record to **Proxied (orange cloud)**. Under **SSL/TLS**, the mode must be **Full (strict)**.
4. *(your PC)* log in to Cloudflare once. A browser window opens and you approve it there:

```powershell
cd frontend; npx wrangler login; cd ..
```

   Then deploy and store the key (paste the frontend key from step 0 when it asks):

```powershell
.\deploy\deploy-frontend.ps1 -SetKey
```

   It prints the test address, like `https://cityguide-frontend.YOURNAME.workers.dev`. Put it in `WorkersDevUrl` in
   `deploy\deploy.settings.json`.
5. Cloudflare → **Turnstile** → your widget → **Hostnames**: add that `workers.dev` host for now, so the forms can be tested.

**Check** *(your PC)*: deploy again so the smoke test runs, and every line must say PASS:

```powershell
.\deploy\deploy-frontend.ps1
```

## 4b. First login and content (on the test address, before the switch)

The new database is empty, so fill it before visitors see it. Do this on the `workers.dev` address:

1. `/admin/login`: log in with the admin email and password from step 2.
2. `/admin/security`: turn on 2-step login (scan the QR code) and **save the 10 recovery codes** somewhere safe.
3. `/admin/settings`: set the city name and the WhatsApp number. Choose whether Properties, Photos and Suggestions are on.
4. `/admin/taxonomy`: replace the placeholder districts with the real ones, and adjust categories if needed.
5. `/admin/import`: download the template, fill in the places, upload, read the preview, confirm.
6. **Remove the admin password from the server:** empty `Admin:Password` in `appsettings.Production.json` and restart
   the site. The account already exists, so the password no longer needs to sit on the server's disk.
7. First backup *(your PC)*:

```powershell
.\deploy\backup-database.ps1
```

**Check:** on your phone, open the `workers.dev` address: browse, search, open a place, call and WhatsApp buttons work,
and logging in to `/admin` asks for the 6-digit code. Send one test suggestion, then delete it in `/admin/suggestions`.

## 5. Rate limits (who protects what)

| Layer | What it does | Where it's set |
|---|---|---|
| Cloudflare WAF rate limiting rule | First line, before the Worker even runs: blocks one address that hammers `/search` or `/directory`. | Dashboard → Security → WAF → **Rate limiting rules**: if *URI Path starts with* `/search` **or** `/directory`, 30 requests per 10 seconds per IP → **Block** for 10 seconds. (The free plan allows one rule.) |
| Cloudflare Bot Fight Mode | Turns away known bad bots. | Security → Bots. |
| .NET API (per visitor) | The real limits: 100 requests per minute overall, search 20 per minute, directory 40, forms 10 per hour, login 8 per 10 minutes. The Worker sends the visitor's address with the key, so each visitor has their own bucket (tested). | `RateLimits` in `appsettings.json`. Override a value in `appsettings.Production.json` if needed. |
| Worker site-info cache | Each page costs **one** API call, not two, so visitors sharing one mobile IP don't hit the limit twice as fast (decision 039). | `frontend/app/lib/site-cache.ts` |
| API key gate | Calls without the frontend key get 403, so nobody can bypass the Worker to copy the directory. | `Frontend:Secret` |

## 6. The switch

1. Cloudflare → DNS: the main domain (`example.com`, and `www` if you use it) must have a **Proxied (orange)** record.
   It has one already if the current site runs behind Cloudflare.
2. *(your PC)* set `"Live": true` in `deploy\deploy.settings.json`, then:

```powershell
.\deploy\deploy-frontend.ps1
```

   From now on, `example.com` is answered by the Worker. Keep `"Live": true` for every later deploy.
3. On the server, set `"ApiOnly": true` in `appsettings.Production.json`, then restart the site in the panel (or
   upload `app_offline.htm` and delete it again). The API host now answers only the API, photos, sitemap, robots.txt,
   manifest and `/healthz`. The old pages answer 404 there.
4. Turnstile → Hostnames: remove the `workers.dev` host, and keep `example.com`.

**Check** *(your PC, in `frontend`)*:

```powershell
node scripts/smoke.mjs https://example.com https://api.example.com --rate
```

All PASS, including "fast repeated searches get 429" and "the old Razor pages are not served on the API host".
(`--rate` blocks your own address for about a minute. That's expected.) The `INFO` line must show `https://example.com`.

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

## Rollback (if something is badly wrong)

1. Cloudflare → Workers → cityguide-frontend → **Settings → Domains & Routes**: delete the `example.com/*` route,
   and set `"Live": false` in `deploy\deploy.settings.json` so the next deploy doesn't add it back. The main domain goes
   back to whatever served it before, within seconds.
2. The old site and its Azure database were never touched, so they work as before. Changes made on the new site
   meanwhile (new places, suggestions) are only in the new database.

## Backups (decision 044)

The database lives on shared hosting, so keep your own copies:

- **Every week**, and **before every API deploy that changes the database** (a new migration):

```powershell
.\deploy\backup-database.ps1
```

  It writes `backups\cityguide-DATE.dump` on your PC. Git ignores that folder. Copy the file somewhere else too
  (cloud drive, USB disk).
- **Photos** are files in `App_Data\uploads` on the server, not in the database. Download that folder now and then
  (File Manager → zip and download, or FTP).
- Check whether your SmarterASP.NET plan includes automatic backups (control panel → Backup), and turn them on if it does.
- **Test a restore once:** create a second, empty database in the panel and restore into it with the `pg_restore` line
  at the top of `deploy\backup-database.ps1`, then delete that test database.

## Later (after a quiet week)

- **Azure:** the old database (`cityguidedb`) is no longer used. Stop it in the Azure Portal so it costs nothing.
  Delete it only after a month without problems, because deleting can't be undone.
- Remove the Razor pages from the code. The API keeps `/healthz`. This is a large deletion, so it's done as its own
  change, and you confirm it first.
- The Linux/nginx files (`docs/LAUNCH.md`, `deploy/nginx.conf`, the systemd and backup files) are only for a Linux
  server. They stay in the repo in case you ever move to one.

## Changing the frontend key later

1. Make a new key (step 0).
2. Put it in `appsettings.Production.json` on SmarterASP and restart the site.
3. *(your PC, in `frontend`)* run `npx wrangler secret put FRONTEND_KEY` straight after.

Between those two steps the pages show an error for a minute, so do it at a quiet time.
