# Launch plan

Written 2026-11-06. Status of the earlier "before going online" list:

| Item | Status |
|---|---|
| Run on a real PostgreSQL | Done (17.7: all migrations, 57 end-to-end checks, production mode) |
| Commit the work | Done (`45422c3`) |
| .NET 10 docs and deploy files | Done |
| 1. Bulk import of places | Done (preview, import and undo checked live; tests added) |
| 2. Admin 2-step login | Done (tests + page checked live; real-phone scan still yours to try) |
| 3. Health page and monitoring | Built and tested (monitor sign-up, test alert and server install of the backup timer are yours to do) |
| 4. SEO and home-screen icon | Built and tested (Rich Results Test, Search Console and a real phone home-screen install are yours to check) |
| 5. Trust and privacy (number-removal route, admin action log) | Built and tested (both approved) |
| 6. Launch day (server, domain, Cloudflare, real data) | Runbook written: docs/LAUNCH.md (the steps themselves are yours) |

Sizes are rough: **S** about 1-2 hours, **M** about half a day, **L** about a day. Each task ends with tests, a live check in the browser, a decision-log entry and its own commit, like the earlier work.

---

## 1. Bulk import of places from a spreadsheet (M-L)

**Why:** an empty directory looks dead, and entering places one by one takes days.

**How it works**
1. `/admin/import` offers a **template to download**: a CSV file with the columns `name, category, sub-category, area, phone, whatsapp, address, description, 24 hours, opens, closes, verified`. The page also lists the valid category and area names.
2. The admin uploads a CSV. Excel's "CSV UTF-8" works. The delimiter is detected (`,` `;` or tab, because Egyptian and European Excel settings differ) and the BOM is ignored.
3. **Preview, nothing saved yet:** a count of valid, skipped and duplicate rows, and a table of the bad rows with the reason in Arabic (unknown category, invalid phone, empty name, ...).
4. **Confirm:** only the valid rows are saved, in one database transaction, and a summary shows how many were added and skipped. The server keeps the uploaded file for 30 minutes and re-checks it on confirm, so the browser is never trusted.

**Rules**
- Category and sub-category are matched by name, ignoring spacing, diacritics and the أ/إ/آ and ى/ي variants. An unknown name makes that row an error; categories are never created by accident from a typo.
- Phones are cleaned with the existing `Phone.Normalize` (Arabic digits, `+20`, spaces). Mobile and landline both allowed.
- **Duplicates:** the same phone *and* the same (normalized) name, in the file or already on the site, is skipped. The same phone with a different name is only a warning and is still imported.
- Imported places are **published immediately** (the admin supplies them) and are **not verified**, unless the file's `verified` column says yes.
- Limits: 2,000 rows, 2 MB (matches the global request-size limit), admin only.

**Needs your OK (schema change):** a nullable `ImportBatchId` on `Places` plus an **"undo this import"** button. A wrong import of 500 rows could otherwise only be fixed by deleting rows one by one. Recommended: yes.

**Library choice:** CsvHelper (one well-known package) rather than hand-writing a parser, because Arabic addresses contain commas and line breaks inside quotes. `.xlsx` files are not supported at first (use "Save as CSV UTF-8").

**Files:** new `Pages/Admin/Import.cshtml(.cs)`, `Services/PlaceImport.cs` (parse, normalize, validate, import), nav chip in `Pages/Admin/_AdminNav.cshtml`, migration (if undo is approved). Reuses `Phone`, `PlaceInput` rules and the taxonomy lookups.

**Tests:** parser (BOM, `;` delimiter, quoted commas and newlines), name normalization, each row error, duplicates inside and across, transaction rollback, undo, and an end-to-end upload through the real app.

**Done when:** a 300-row sample file previews and imports correctly on PostgreSQL, bad rows are explained, and the import can be undone.

---

## 2. Admin 2-step login (M)

**Why:** `/admin` is on a public address and controls everything; a stolen password should not be enough.

**How:** ASP.NET Identity already has the database columns for this, so **no migration**.
- New page `/admin/security`: set up an authenticator app by scanning a QR code (or typing the key), confirm with a first code, and receive **10 one-time recovery codes** to store safely.
- Login changes: after the password, if 2-step login is on, ask for the 6-digit code at `/admin/login/code`. There is also a "use a recovery code" option and an optional "remember this browser for 30 days".
- Attempts on the code page share the existing login rate limit and lockout.
- A way to turn it off from the same page (needs the password and a code).
- A documented emergency reset (`docs/SECURITY.md`): how to clear 2-step login with one SQL command on the server if the phone is lost.

**Needs your OK (new package):** QRCoder (small, MIT) to draw the QR code as an inline image. Without it the page can only show the key to type by hand. Recommended: use QRCoder.

**Files:** `Pages/Admin/Login.cshtml.cs` (second step), new `Pages/Admin/Security.cshtml(.cs)` and `LoginCode.cshtml(.cs)`, `Program.cs`, `docs/SECURITY.md`.

**Tests:** code generation and validation with a known key, wrong code, recovery code works once, lockout still applies, login without 2-step is unchanged.

**Done when:** you can log in with the password plus an authenticator code on your own phone, and recovery codes work.

---

## 3. Health page and monitoring (S-M)

**Why:** right now you would only learn the site is down from a visitor.

**How**
- `/healthz`: returns `200 ok` when the app can reach the database, otherwise `503`. It shows no details, is not rate-limited or bot-filtered, and is never cached.
- `docs/SECURITY.md` section "Monitoring": sign up for a free uptime monitor (UptimeRobot, Better Stack...) that checks `/healthz` every 5 minutes and alerts you by email or WhatsApp; `journalctl` commands for reading the app log; log rotation; disk-space and backup-age checks.
- A **daily backup script** for the repo's `deploy/` folder (`pg_dump` to a dated, compressed file, keep 14 days, optional copy to another place) with restore steps.
- Optional later: error tracking (Sentry). Not needed for launch; the log plus uptime alerts is enough.

**Files:** `Program.cs` (health check), `Services/RateLimits.cs` and `SecurityMiddleware.cs` (exempt `/healthz`), `deploy/backup.sh`, `deploy/cityguide-backup.service` + `.timer`, `docs/SECURITY.md`.

**Tests:** 200 when the database works, 503 when it does not, not limited by the global rate limit, no secrets in the body.

**Done when:** the monitor shows green and you have received one test alert.

---

## 4. SEO and home-screen icon (M)

**Why:** Google should show place pages properly, and visitors should be able to add the site to their phone's home screen.

**SEO**
- A **canonical link** on every page (own address, without tracking parameters). Pages filtered by district get `noindex` so thin duplicates do not compete; sub-category pages stay indexable.
- **Structured data** on place pages (`LocalBusiness`: name, phone, address, opening hours, area) and on the home page (`WebSite`). The structured-data tag is data, not code, so it needs no change to the Content-Security-Policy, but the test that forbids inline scripts will be taught to allow `type="application/ld+json"`.
- A **default share image** (1200x630) for links shared on WhatsApp and Facebook when a place has no photo.
- Sitemap already exists; add it to Google Search Console (a step for you).

**Home screen**
- `site.webmanifest` (name, colours, `display: standalone`, Arabic and right-to-left), icons 192 and 512 px, an Apple touch icon (180 px) and an SVG favicon, drawn from the existing teal pin logo. The images are generated once with SkiaSharp (already a dependency) and committed.

**Files:** `Pages/Shared/_Layout.cshtml`, `Pages/Places/Details.cshtml`, `Pages/Directory/Category.cshtml`, `wwwroot/` (manifest, icons, share image), `Services/SecurityMiddleware.cs` only if the policy needs a change (it should not), tests.

**Tests:** canonical and `noindex` rules, structured data is valid JSON with the right fields, manifest and icons are served.

**Done when:** a place page passes Google's Rich Results Test and the site can be added to a phone's home screen with its icon.

---

## 5. Trust and privacy, before wide promotion (S-M)

- **"Remove my number" route:** anyone can submit a place with someone else's phone number. Add clear text on the policy page and on every place page's report form ("طلب حذف الرقم"), with removal handled first in the admin queue. No new table: reports already exist.
- **Admin action log** (needs your OK, schema change): who approved, edited or deleted what and when, shown at `/admin/log`. Useful the moment a second person gets admin access.

---

## 6. Launch day (mostly your steps)

You do: choose and pay for the server, buy or pick the domain, create the Cloudflare account and put the domain behind it, create the Turnstile keys, sign up for the uptime monitor and Google Search Console, and **collect the real places** (shop owners, a council list, Google Maps) into the template from task 1.

I can do: prepare the exact server commands for your chosen host, the final `cityguide.env`, and walk through `docs/SECURITY.md` with you as a checklist. Before opening to the public: log in once in production mode, turn on 2-step login, set the city name and WhatsApp number at `/admin/settings`, import the first batch, and check the monitor and a restore from backup.

---

## Open decisions (my defaults, change any)

1. Imported places are published immediately and not marked verified. **Default: yes.**
2. Add `ImportBatchId` and an "undo this import" button (schema change). **Default: yes.**
3. Add the QRCoder package for the 2-step login QR code. **Default: yes.**
4. Add the admin action log (schema change) in task 5. **Default: yes, after launch if time is short.**
5. Error tracking (Sentry): **Default: not for launch.**
