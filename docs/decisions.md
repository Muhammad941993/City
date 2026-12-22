# Decision Log

Important technical decisions in this project and why we made them.
Newest at the bottom. Never delete entries; mark changed ones "Superseded by NNN".

Status: Accepted · Asked user · Superseded by NNN

---

## 001 – Upgrade from .NET 8 to .NET 10
- **Date:** 2026-10-15
- **Status:** Accepted
- **Context:** The installed SDK is 10.0.401, but the projects targeted `net8.0`.
- **Options considered:** A – install the .NET 8 SDK alongside / B – move the projects to `net10.0`.
- **Decision:** B. Target `net10.0` and move EF Core, Identity, Npgsql and `dotnet-ef` to 10.x.
- **Why:** Matches what is installed; .NET 8 is the older release. Build and all 39 tests pass.
- **Trade-offs:** The `deploy/` setup and README still mention .NET 8 and must be updated before deploying.
- **Revisit if:** The production server cannot run .NET 10.
- **Learn more:** Glossary: Target framework, NuGet package.

---

## 002 – Optional in-memory database for local development
- **Date:** 2026-10-15
- **Status:** Asked user
- **Context:** The app needs PostgreSQL, which is not installed on this machine (no Docker either).
- **Options considered:** A – install PostgreSQL / B – in-memory database in Development only / C – user installs it themselves.
- **Decision:** B. Setting `Database:InMemory=true` (Development only) makes `Program.cs` use EF Core's in-memory provider instead of Npgsql.
- **Why:** Lets us view the pages immediately with no install. Production and default runs still use PostgreSQL.
- **Trade-offs:** Data is lost on every restart and behaviour can differ slightly from PostgreSQL (no real SQL, no migrations).
- **Revisit if:** We need to test migrations or real queries; then use a real PostgreSQL.
- **Learn more:** Glossary: In-memory database, EF Core.

---

## 003 – Admin-controlled feature switches stored in the database
- **Date:** 2026-11-03
- **Status:** Asked user
- **Context:** We launch with services/phones only; property listings come in a later launch, and other features (e.g. restaurants) may follow. Each needs an easy on/off.
- **Options considered:** A – config-file flags / B – admin toggles saved in the database / C – config defaults plus admin override.
- **Decision:** B. A `FeatureSettings` table (key + enabled), a cached `FeatureService`, an admin page `/admin/settings`, and one global page filter that answers 404 for the pages of a switched-off feature.
- **Why:** The admin can flip a feature live with no deploy or restart. The 404 filter stops hidden pages being reached by typing the URL. A new feature is one entry in `Features.All` plus wrapping its UI in `Flags.IsEnabled(...)`.
- **Trade-offs:** One new table and migration (`AddFeatureSettings`). The cache lives in one server process, so running several servers would need a shared cache. Properties default to OFF, so existing deployments hide properties after the update until the admin turns them on.
- **Revisit if:** We run more than one app instance, or want per-feature settings beyond on/off.
- **Learn more:** Glossary: Feature flag, Page filter. Files: `Services/FeatureService.cs`, `Pages/Admin/Settings.cshtml`.

---

## 004 – "Images" as a second feature switch (off at launch)
- **Date:** 2026-11-03
- **Status:** Accepted
- **Context:** Free hosts lose uploaded files on redeploy, and the first launch is services/phones only, so images are postponed.
- **Options considered:** A – remove the upload code for now / B – reuse the feature switch from decision 003.
- **Decision:** B. `Features.Images` (default OFF). When off, the add/edit forms hide the upload field and the server ignores any uploaded files; place pages, cards and share previews show no photos.
- **Why:** No code is deleted, and turning it on later is one click at `/admin/settings`. Existing images stay in the database and appear again when switched on.
- **Trade-offs:** Photos already uploaded are hidden, not deleted, while the switch is off. Property images are covered by the Properties switch.
- **Revisit if:** We move uploads to object storage (e.g. Cloudflare R2) and want images on.
- **Learn more:** Decision 003; `Services/FeatureService.cs`.

---

## 005 – City name editable by the admin (saved in the database)
- **Date:** 2026-11-03
- **Status:** Accepted
- **Context:** The city name was only set in config (`Site:CityName`), so changing it needed a redeploy.
- **Options considered:** A – keep config only / B – new `SiteSettings` table (key + text value) edited at `/admin/settings`.
- **Decision:** B. A saved name overrides the config value by updating the shared `SiteOptions`, so every page that shows the site name changes at once. Config remains the default until the admin saves.
- **Why:** Same approach as the feature switches (decision 003); no page needed changing. The table is generic, so other texts (e.g. the WhatsApp number) can be added later.
- **Trade-offs:** One new table/migration (`AddSiteSettings`). The value is cached in the app process, like the feature switches.
- **Revisit if:** We run several app instances; then the cache needs sharing.
- **Learn more:** `Services/SiteSettingsService.cs`, `Pages/Admin/Settings.cshtml`.

---

## 006 – Site WhatsApp number editable by the admin; property text follows the Properties switch
- **Date:** 2026-11-03
- **Status:** Accepted
- **Context:** The About/Contact/Policy pages still talked about properties, and "Contact us" showed a placeholder when no number was configured.
- **Options considered:** A – edit the page text by hand now and again at the next launch / B – make the text follow the Properties switch and make the WhatsApp number an admin setting.
- **Decision:** B. About, Policy, the 404 page and the default meta description switch wording with `Features.Properties`. The WhatsApp number is stored in `SiteSettings` (same table as decision 005); an empty number hides the "Contact us" section and its footer link.
- **Why:** No page edits are needed when properties launch, and visitors never see a placeholder.
- **Trade-offs:** Only mobile numbers are accepted (WhatsApp links need one).
- **Revisit if:** The site needs more contact methods (email, phone, address).
- **Learn more:** Decision 005; `Services/SiteSettingsService.cs`.

---

## 007 – Category icons: bigger built-in set with Arabic names and a visual picker
- **Date:** 2026-11-03
- **Status:** Accepted
- **Context:** The category icon dropdown showed English keys, there were only 11 icons, and top-level categories could not be deleted.
- **Options considered:** A – let the admin upload their own icon files / B – a larger built-in icon set chosen from a picker.
- **Decision:** B. `Icons.Choices` lists 23 icons with Arabic labels; the new-category form shows them as a clickable grid, edit rows use an Arabic dropdown. Top-level categories can be deleted when they have no sub-categories and no places.
- **Why:** Built-in SVG icons match the site style, need no file storage (images are off for now) and cannot break layout. Uploads would need the image storage we postponed.
- **Trade-offs:** The admin can only pick from our list; a new icon needs a code change (one line in `Icons.cs` plus its label).
- **Revisit if:** Admins regularly need icons that are not in the list.
- **Learn more:** `Services/Icons.cs`, `Pages/Admin/Taxonomy.cshtml`.

---

## 008 – Visitor suggestions as a moderated poll
- **Date:** 2026-11-05
- **Status:** Asked user
- **Context:** We want visitors to tell us which feature to build next, without letting anyone publish text on the site unreviewed.
- **Options considered:** A – a plain "contact us" message box / B – a poll where visitors add options, hidden until the admin publishes them, and vote on published ones.
- **Decision:** B. New `Suggestions` table (`Text`, `IsPublic` default false, `Votes`). Public page `/suggestions`; admin page `/admin/suggestions` with publish/hide, delete, bulk actions, paging and a 30-day clean-up. Votes: one per device, remembered in a cookie (`cg.votes`), with a per-IP rate limit (5 new suggestions and 60 votes per hour). No contact details are collected. A feature switch (`Features.Suggestions`, default ON) can hide the page.
- **Why:** The admin controls what the public sees. Visitors need no account. A cookie instead of a vote table keeps the schema small.
- **Trade-offs:** Cookie votes can be cheated by clearing cookies or using another browser, so counts are a guide, not an election. Admins cannot reply to senders (text only).
- **Revisit if:** Spam gets through (add stricter limits or a vote table), or you want to reply to senders (add optional contact).
- **Learn more:** Glossary: Rate limiting. Files: `Services/SuggestionService.cs`, `Services/RateLimits.cs`, `Pages/Suggestions`, `Pages/Admin/Suggestions`.

---

## 009 – One navigation list with a "More" menu; suggestions link moves to the top menu
- **Date:** 2026-11-05
- **Status:** Accepted
- **Context:** The suggestions link was hidden in the footer. We also needed to know how the menus behave when more pages (properties, markets, restaurants, jobs...) are added. A test with 7 items broke the desktop header (wrapped labels, page overflowed sideways) and crammed 8 tabs into the phone bottom bar.
- **Options considered:** A – shrink text and keep everything visible / B – scroll the menu sideways / C – show the first few items and put the rest in a "المزيد" menu.
- **Decision:** C. One `navItems` list in `Pages/Shared/_Layout.cshtml` feeds both menus; new pages are added before `suggestions`, which stays last. Phone bar: up to 4 items, otherwise 3 + "المزيد" (+ the add button). Desktop: 3 or fewer items are plain links; with more, 2 show below 1200px and 4 from 1200px, the rest go in "المزيد". The footer link was removed.
- **Why:** No horizontal overflow at 375 / 900 / 1200px and tap targets stay large; the same rule works for any number of features. `<details>` needs no JavaScript to open (a few lines in `site.js` close it on outside tap / Escape).
- **Trade-offs:** Items in "المزيد" are one tap further away, and suggestions moves into it once there are more than 4 pages.
- **Revisit if:** One page becomes far more important than the rest (move it to the front or give it a button).
- **Learn more:** Decision 008; `wwwroot/css/site.css` ("More" menu section).

---

## 010 – Security hardening: layered limits, headers, admin hardening
- **Date:** 2026-11-05
- **Status:** Asked user
- **Context:** Before launch we needed protection against bulk scraping of the phone directory, abuse of search/login/forms, and common web attacks. Phone numbers must stay visible (that is the product).
- **Options considered:** A – only throttle and keep numbers visible / B – tap-to-reveal numbers / C – login-only numbers. For `/admin`: public URL with strong login, or restricted to the owner's IP.
- **Decision:** A, and a public `/admin` with a strong login. Per-IP limits (100 pages/min overall, directory 40/min, search 20/min, login 8 per 10 min, forms 10/hour; configurable in `RateLimits`), directory lists 30 per page, a filter for empty/scraper-library User-Agents, Content-Security-Policy and other headers, hardened admin cookie and lockout, production refuses weak admin passwords, smaller request bodies, a stricter `deploy/nginx.conf`, and `docs/SECURITY.md` (server checklist, Cloudflare).
- **Why:** Makes copying the whole list slow without hurting visitors or search ranking. Limits sit at 100/min rather than lower because many mobile users share one IP (carrier NAT). The CSP forced moving inline `onclick`/`onchange` handlers into `site.js` (`data-confirm`, `data-autosubmit`, `data-select-all`); a test now fails if inline handlers or scripts come back.
- **Trade-offs:** A determined scraper with many IPs is slowed, not stopped. The User-Agent filter is easy to bypass. A shared office/carrier IP could hit a limit (tune in config). Rate-limit state is in memory (resets on restart; per server). The page number now uses `?p=` because `?page=` is reserved by Razor Pages (this also fixed a bug where the properties list could never leave page 1).
- **Revisit if:** Scraping gets through (turn on Cloudflare rules, tighten limits), real users get 429s (raise limits), more than one person gets admin access (add 2-step login), or we run several app servers (move limits to nginx/Cloudflare or a shared store).
- **Learn more:** `docs/SECURITY.md`, `Services/RateLimits.cs`, `Services/SecurityMiddleware.cs`, `Pages/Directory/Category.cshtml.cs`.

---

## 011 – Dev-only demo data switch for layout testing
- **Date:** 2026-11-05
- **Status:** Accepted
- **Context:** We needed to see how the site looks with many sections and many places, without typing hundreds of rows by hand.
- **Options considered:** A – add rows through the admin pages by script / B – a development-only seeder switch.
- **Decision:** B. `Database__SeedDemo=true` (Development only, `Data/DemoData.cs`) adds 4 sections (pets, cars, fitness, finance) with 2 sub-sections and 60 published places each. It runs once and cannot run in production (guarded by `IsDevelopment()`).
- **Why:** Fast, repeatable, and keeps test data out of the real seed. Combine with `Database__InMemory=true` so nothing persists.
- **Trade-offs:** The demo places have made-up names and numbers; never use this switch against a real database.
- **Revisit if:** We want richer fake data (photos, properties).
- **Learn more:** `Data/DemoData.cs`, `tests/CityGuide.Tests/DemoDataTests.cs`.

---

## 012 – Directory pages show 15 places; search works on both databases
- **Date:** 2026-11-05
- **Status:** Accepted (changes the page size chosen in decision 010)
- **Context:** With 60 places in a section, 30 tall cards per page felt crowded, especially on phones (about 8 screens of scrolling). Separately, `/search` crashed with a 500 in the development database because it used PostgreSQL's `ILike`.
- **Options considered:** Page size 30 (as before) / 15 / 20. Search: keep `ILike` and only fix it for development / use `LOWER(column) LIKE lower(pattern)`, which both PostgreSQL and the in-memory database understand.
- **Decision:** 15 per page (`CategoryModel.PageSize`). The demo sections now have 4 sub-sections of 15, so picking a sub-section shows one page. Search lowercases both sides and uses `EF.Functions.Like`, with the same `%` and `_` escaping as before.
- **Why:** About half the scrolling per page, and still hard to bulk-copy. One search code path means the tests that run against the in-memory database exercise the same query that runs in production.
- **Trade-offs:** A big section needs more page taps (60 places = 4 pages). `lower(column) LIKE` cannot use a plain index; if search gets slow with thousands of places, add a trigram index and go back to `ILike` for PostgreSQL only.
- **Revisit if:** Search becomes slow, or users ask for "show more" instead of pages.
- **Learn more:** `Pages/Search.cshtml.cs`, `tests/CityGuide.Tests/SearchTests.cs`.

---

## 013 – Search results are paged (15 per page, both groups together)
- **Date:** 2026-11-05
- **Status:** Accepted
- **Context:** Search showed up to 30 results at once with no way to see more, which was crowded and also hid anything past 30.
- **Options considered:** Separate pagers for places and properties / one shared page number / "show more" button.
- **Decision:** One shared `?p=` page number. Page N shows the Nth 15 results of each group (directory and, when on, properties). Headings show the real totals; a group that has run out says "خلصت نتائج ..." while the other continues. Out-of-range pages fall back to a real page.
- **Why:** One pager is simpler for visitors and for the page, and works without JavaScript. Fixed order (verified first, then name, then id) keeps pages stable.
- **Trade-offs:** When one group is much longer than the other, later pages show only the longer group.
- **Revisit if:** Visitors mostly want just one group (add tabs per group).
- **Learn more:** `Pages/Search.cshtml.cs`, `tests/CityGuide.Tests/SearchTests.cs`.

---

## 014 – Search can be narrowed by category (picker + chips with counts)
- **Date:** 2026-11-05
- **Status:** Asked user
- **Context:** One big search mixes everything; visitors with many results want to narrow to one kind of place, but often do not know the category before they search.
- **Options considered:** A – force a category before searching / B – separate result pages per category / C – keep one search, add a category picker and chips showing the result count per category.
- **Decision:** C. `?cat=<slug>` narrows to one top-level category (sub-categories included); `?cat=_properties` shows properties only (only when that feature is on). The picker sits under the search box (default "كل التصنيفات") and the chips ("الكل (60) · سيارات (15) …") show where the results are. Unknown categories mean "everything". Paging keeps the chosen category. Counts are one extra grouped query.
- **Why:** The default stays "search everything", so nobody misses results by choosing wrongly, while the chips make a long result list easy to cut down. `_properties` has an underscore, which category slugs cannot contain, so it can never clash with a real category.
- **Trade-offs:** Chip counts are for the whole search (not only the current page). The search box in the page header and on the home page is still global; the per-category search box on category pages is not built yet.
- **Revisit if:** Visitors mostly search inside one category (add the scoped search box on `/directory/{slug}`).
- **Learn more:** `Pages/Search.cshtml(.cs)`, `tests/CityGuide.Tests/SearchTests.cs`, `wwwroot/js/site.js` (chip reveal).

---

## 015 – Place cards: one column everywhere, compact card
- **Date:** 2026-11-05
- **Status:** Accepted
- **Context:** On wide screens the place list used two columns, and each card had three stacked rows (name, number, three buttons) about 230px tall on a phone. The "التفاصيل" button repeated what tapping the name already did.
- **Options considered:** Keep two columns on desktop / one column everywhere with a compact card / a table-like list.
- **Decision:** One column on every screen size (search and section pages), in a centered 860px reading column (`.list-page`). The card's top part (avatar, name, area, open/closed) is the link to the place page, with a small arrow. The phone number and the green call button share a row, and WhatsApp is a compact icon button (the word "واتساب" appears from 900px up). On screens from 640px the card becomes a single row: info on one side, number and buttons on the other. The "التفاصيل" button was removed.
- **Why:** A directory is scanned top to bottom and used for one action (call), so a single column is easier to read and scan, avoids eyes jumping between columns, and keeps tap targets large. Cards are about a third shorter on phones (157px against about 230px) so more results fit on a screen, and wide screens no longer stretch or crowd the content.
- **Trade-offs:** Wide screens show fewer cards at once than two columns would. The details link is now less visible than a button, so it relies on the arrow and on people tapping the name.
- **Revisit if:** Users do not find the place page (add a "التفاصيل" link back), or a denser view is wanted (add a compact toggle).
- **Learn more:** `Pages/Shared/_PlaceCard.cshtml`, "Place cards" in `wwwroot/css/site.css`.

---

## 016 – Bulk import: preview first, server keeps the file, re-check on confirm
- **Date:** 2026-11-06
- **Status:** Accepted
- **Context:** An empty directory looks dead and adding places one by one takes days. Imports can be wrong (typos, duplicates), so they must be safe to try.
- **Options considered:** A – import straight away on upload / B – preview, then confirm using rows sent back by the browser / C – preview, keep the file on the server, re-check it on confirm.
- **Decision:** C. `/admin/import` takes a CSV, shows counts and a table of bad rows with Arabic reasons, and saves nothing. The file is held in the app's memory cache for 30 minutes under a random token. Confirm re-runs the full check on that file, then saves every valid row with one `SaveChanges` call (one database transaction: all or nothing). The token is removed first, so a double click cannot import twice. Limits: 2000 rows, 2 MB, admin only.
- **Why:** Re-checking on the server means the browser cannot inject rows or ids. Categories and areas are matched by name and never created, so a typo makes an error row instead of a junk category. Same phone and same name is skipped; the same phone with another name only warns (shared numbers are common).
- **Trade-offs:** The cache lives in one process, so a restart or a second server loses a pending preview (the admin just uploads again). Imported places are published at once and unverified unless `verified` says yes. `.xlsx` is not supported; use «CSV UTF-8».
- **Revisit if:** The app runs on several servers (store the file in the database or on disk instead).
- **Learn more:** `Services/PlaceImport.cs`, `Pages/Admin/Import.cshtml(.cs)`, `tests/CityGuide.Tests/PlaceImportTests.cs`. Glossary: CSV, Memory cache, Normalization.

---

## 017 – CsvHelper 33.1.0 for reading CSV files
- **Date:** 2026-11-06
- **Status:** Asked user
- **Context:** Arabic addresses contain commas and line breaks inside quotes, which breaks naive `Split(',')` parsing.
- **Options considered:** A – CsvHelper / B – hand-written parser.
- **Decision:** A. Version pinned to 33.1.0: the newest release on NuGet (34.0.0) is a rewrite with a different API and little documentation, so we stay on the established one. Delimiter detection and the BOM are handled by our own few lines around it.
- **Why:** Quoted fields, escaped quotes and odd line endings are the classic CSV bugs; a mature library already handles them.
- **Trade-offs:** One more dependency to keep updated.
- **Revisit if:** A security fix lands only in a newer major version, or the new API is documented and stable.
- **Learn more:** `Services/PlaceImport.cs` (`Read`), glossary: Delimiter, NuGet package.

---

## 018 – ImportBatchId on Places for "undo this import"
- **Date:** 2026-11-06
- **Status:** Asked user
- **Context:** A wrong import of hundreds of rows could otherwise only be fixed by deleting places one by one.
- **Options considered:** A – no schema change, manual cleanup / B – nullable `Places.ImportBatchId` (uuid) with an index, and an undo button.
- **Decision:** B. Each confirmed import gets a new random batch id stamped on its places. The import page lists the recent batches with a «تراجع عن الاستيراد» button that deletes every place of that batch (and any photos added to them since).
- **Why:** One click undoes a mistake; the column is nullable, so existing places and normal submissions are untouched. The migration is small and reversible (`ef migrations remove` before deploy, or its `Down`).
- **Trade-offs:** Undo deletes the whole batch, including places the admin edited after importing. Places keep the batch id forever, so the list of batches only grows slowly.
- **Revisit if:** Admins need to undo part of a batch (add a per-place action) or want a history that outlives deleted places (separate `ImportBatches` table).
- **Learn more:** `Data/Migrations/20261106060450_AddPlaceImportBatch.cs`, `PlaceImport.UndoAsync`. Glossary: Migration.

---

## 019 – Admin 2-step login with ASP.NET Identity's built-in authenticator support
- **Date:** 2026-11-06
- **Status:** Asked user (plan approved: "start task 2"; QRCoder taken from the plan's default)
- **Context:** `/admin` is public and controls everything; a stolen or guessed password should not be enough.
- **Options considered:** A – authenticator app (TOTP) via Identity's built-in provider / B – codes by email or SMS / C – hardware keys (passkeys).
- **Decision:** A. No new tables or migration: Identity already stores the key, the on/off flag and recovery codes. Login: password, then `/admin/login/code` (6-digit code, or a recovery code, with optional «remember this browser 30 days»). Setup and turn-off at `/admin/security` (turn-off needs the password and a current code, and also discards the old key and recovery codes). Both new pages use the existing login rate limit, and wrong codes count toward the existing 5-try lockout. QR image drawn with QRCoder 1.8.1 as an inline `data:` PNG (the CSP already allows `data:` images), so no external service sees the key. Emergency reset is documented in `docs/SECURITY.md`.
- **Why:** Email and SMS need a paid or extra service and are weaker (SIM swaps, mailbox takeover). TOTP is free, offline and standard. Using Identity's provider avoids writing our own crypto.
- **Trade-offs:** Losing the phone without recovery codes needs one SQL command on the server. Recovery codes are shown once; regenerating means turning 2-step off and on. The code page trusts the short-lived "password passed" cookie that Identity issues (SameSite=Strict).
- **Revisit if:** More people get admin accounts (add per-user setup prompts) or passkeys become easy to support.
- **Learn more:** `Pages/Admin/Security.cshtml(.cs)`, `LoginCode.cshtml(.cs)`, `Services/TwoFactor.cs`, `tests/CityGuide.Tests/TwoFactorTests.cs`. Glossary: Recovery codes, TOTP.

---

## 020 – Health check at /healthz, nightly pg_dump by a systemd timer
- **Date:** 2026-11-06
- **Status:** Accepted
- **Context:** Without monitoring, the first sign of an outage would be a visitor telling you. There was also no backup mechanism, only advice to make one.
- **Options considered:** A – ASP.NET `AddHealthChecks` with a detailed JSON report / B – one tiny endpoint, plain text, no details / C – let the monitor just load the home page. For backups: cron vs systemd timer; a script run as the app user vs as `postgres`.
- **Decision:** B. `/healthz` runs `CanConnectAsync` on the database with a 5-second limit and answers `ok` (200) or `unavailable` (503), with `Cache-Control: no-store`. GET and HEAD both work. It is exempted by name in the global rate limiter and in the bot filter, so protections never cause a false alarm. The database check sits behind a small interface (`IDbHealth`) so tests can simulate an outage, a crash and a hang. Backups: `deploy/backup.sh` run by `cityguide-backup.timer` as the `postgres` OS user (peer login, so no database password is stored anywhere), writing atomically, keeping 14 days, with optional photo archive and `rsync` copy. `.gitattributes` forces LF on server files, because Windows CRLF breaks shell scripts.
- **Why:** The details a health report could show (versions, connection strings) help attackers more than the owner, and the owner only needs "up or down". Loading the home page as the check would hide a broken database behind cached or static content and would count against rate limits. The timer's `Persistent=true` catches up after downtime, which plain cron does not.
- **Trade-offs:** `/healthz` proves the app and database answer, not that every page works. The photo-folder backup is a full archive each night (fine for a city directory, wasteful if photos grow to many GB). A backup left on the same disk does not survive a lost server; the docs say so and offer `COPY_TO`.
- **Revisit if:** Photos get large (switch to incremental sync) or more checks are wanted (disk space, queue lengths): add a second, authenticated endpoint rather than widening this one.
- **Learn more:** `Services/Health.cs`, `deploy/backup.sh`, `deploy/cityguide-backup.*`, `tests/CityGuide.Tests/HealthTests.cs`, `docs/SECURITY.md` ("Monitoring and backups"). Glossary: Health check, pg_dump, systemd timer, Uptime monitor.

---

## 021 – SEO basics and home-screen install (canonical, noindex rules, JSON-LD, manifest)
- **Date:** 2026-11-06
- **Status:** Accepted
- **Context:** Google should list place pages properly, shared links should look good on WhatsApp/Facebook, and visitors should be able to add the site to their phone's home screen.
- **Options considered:** For duplicates: noindex vs canonical-to-parent for district-filtered lists. For the manifest: a static file vs generated. For the share image: with the city name drawn on it vs logo only.
- **Decision:**
  1. **Canonical link** on every indexable page: its own address minus tracking parameters (`utm_*`, `fbclid`, `gclid`...); other parameters like `?purpose=Rent` are kept because the sitemap lists them. Category pages set it themselves (`?sub=` and `?p=` only).
  2. **District-filtered category pages are `noindex`** and, like every noindex page, carry **no canonical** (the two signals would contradict). Sub-category pages stay indexable.
  3. **JSON-LD** `LocalBusiness` on place pages (name, phone in `+20` form, address, area, hours, map, photo) and `WebSite` on the home page. The JSON encoder escapes `<`, `>` and `&`, so a place name cannot close the script tag, and a test proves it. The tag is written as raw HTML because Razor's script tag helper otherwise turns the `+` in the type into `&#x2B;`. The CSP needs no change (it is data), but the inline-script test now allows `type="application/ld+json"`.
  4. **Manifest generated** at `/site.webmanifest` from the city name (static icons 192/512, a maskable 512, an Apple 180, an SVG favicon), all drawn from the existing pin logo with SkiaSharp. The generator is kept in `tools/icongen`.
  5. **Default share image** (1200x630, logo only) is used when a place has no photo. It has no text: SkiaSharp cannot shape Arabic without another library, and unshaped Arabic looks broken.
- **Why:** Canonical fixes the biggest duplicate source (WhatsApp links with tracking parameters). noindex is simpler and safer than canonicalizing filtered lists to a parent whose content differs. A generated manifest avoids a stale name after the admin renames the city.
- **Trade-offs:** The share image says nothing in words. Short numbers (123, 122) are kept as-is in JSON-LD and are not valid international numbers; search engines tolerate it. Opening hours cover all days except the weekly day off (the data has no per-day hours).
- **Revisit if:** Rich Results Test shows warnings (adjust fields), or you want a per-city share image with text (add a shaping library such as SkiaSharp.HarfBuzz).
- **Learn more:** `Services/Seo.cs`, `Pages/Shared/_Layout.cshtml`, `Pages/Directory/Category.cshtml`, `tools/icongen`, `tests/CityGuide.Tests/SeoTests.cs`. Glossary: Canonical URL, JSON-LD, noindex, Web app manifest.

---

## 022 – "Remove my number" is a marked report, handled first in the queue
- **Date:** 2026-11-06
- **Status:** Accepted
- **Context:** Anyone can submit a place with someone else's phone number. The owner of that number needs an obvious, fast way to get it removed, without us building accounts or a new workflow.
- **Options considered:** A – a separate `RemovalRequests` table and page / B – reuse reports, with a marker on the message / C – only a line of text telling people to use WhatsApp.
- **Decision:** B. The report form on every place page now has a plain note and two buttons: «ابعت البلاغ» and «طلب حذف الرقم». The removal button needs no text and saves a normal `Report` whose message starts with `Report.RemovalPrefix`. In `/admin` those reports are sorted first, get a «طلب حذف رقم» badge, and have a one-click «إخفاء المكان وإغلاق الطلب» button: it rejects the place (so it disappears from the public but can be restored from its admin page) and closes every open report about it. The policy page and the add-a-place form now say that numbers need their owner's permission and that removal is always possible.
- **Why:** The plan said "no new table: reports already exist", and a marker needs no migration. Hiding instead of deleting makes a wrong or abusive request reversible. Everything stays one admin queue.
- **Trade-offs:** The marker is a text prefix, so a visitor typing the same words in a plain report would be treated as a removal request (they just get priority; nothing is hidden without the admin's click). We do not verify that the requester really owns the number; the admin decides, and hiding is reversible. Anyone can also abuse the button to hide a competitor's number, which is why the click is the admin's, not automatic.
- **Revisit if:** There are many requests or abuse (add a `Kind` column and a reply-by-WhatsApp step to confirm ownership).
- **Learn more:** `Domain/Entities.cs` (`Report`), `Pages/Places/Details.cshtml(.cs)`, `Pages/Admin/Index.cshtml(.cs)` (`HidePlace`), `tests/CityGuide.Tests/TrustTests.cs`.

---

## 023 – Admin action log (new `AdminLog` table, best-effort writes)
- **Date:** 2026-11-06
- **Status:** Asked user
- **Context:** Once a second person has admin access, "who deleted this?" has no answer, and a mistaken delete leaves no trace.
- **Options considered:** A – rely on the server log files / B – a database table written by a small service and shown at `/admin/log` / C – full row-version history of every change.
- **Decision:** B. New table `AdminLog` (time, admin login, action key, target type and id, a short Arabic summary written at the time). `AdminLog.WriteAsync` is called by `Moderation` (approve, reject, close, delete of places and properties), the place and property editors (create, edit, verify, flags), the CSV import and its undo, and the report buttons. `/admin/log` is read-only, newest first, 50 per page, filterable by action. The summary includes the name, so a deleted place is still readable in the log.
- **Why:** A table is searchable from the admin, survives log rotation, and costs one small migration. Full history (C) is much bigger than the need.
- **Trade-offs:** Writes are best effort in a separate save: if the log write fails the action stands and the failure goes to the app log, so a moderation click never fails because of the log, but in rare cases an action could be missing from it. Not logged: category/area edits, settings changes, photo deletion, logins. There is no automatic cleanup; the table grows by a few rows per admin action.
- **Revisit if:** Several admins need stronger guarantees (write the log row in the same transaction as the change) or the table gets large (delete rows older than a year).
- **Learn more:** `Domain/AdminLogEntry.cs`, `Services/AdminLog.cs`, `Pages/Admin/Log.cshtml(.cs)`, migration `AddAdminLog`. Glossary: Audit log.

---

## 024 – Launch runbook: provider-neutral Ubuntu steps, publish on your PC, Cloudflare address file
- **Date:** 2026-11-07
- **Status:** Accepted
- **Context:** Launch day is mostly server work. The plan said to prepare exact commands for the chosen host, but no host has been chosen yet, and the repo had only a short deploy list.
- **Options considered:** A – wait until a host is chosen and write host-specific steps / B – a numbered, copy-paste runbook for plain Ubuntu LTS that works on any VPS / C – an all-in-one install script.
- **Decision:** B, in `docs/LAUNCH.md`. Every step ends with a "Check" line. Secrets (database password, admin password) are generated on the server with `openssl` and written straight into the `chmod 600` settings file, never into the repo. The app is built and published on the owner's PC and copied with `scp`/`rsync`, so the server needs only the runtime (no SDK, no source code). Cloudflare's real-visitor-address setup goes into its own `/etc/nginx/conf.d/cloudflare-realip.conf`, generated from Cloudflare's published address lists, so the site's nginx file stays untouched. Fixes made to `deploy/nginx.conf` while writing it: the admin login limit now also covers the 2-step code page and the security page, and the CSV import page is allowed an upload body (it was stuck under nginx's 2 MB default). Documented that the admin account is only created once, so a lost password is reset by deleting the account and restarting; and that `Admin__Password` can be blanked after the first login.
- **Why:** A script would hide what runs as root on a new server; for a first launch the owner should see each command and its check. Provider-neutral steps cost nothing extra and stay valid if the host changes.
- **Trade-offs:** Many manual copy-paste steps (about an hour). No automation for repeat deployments beyond the short "Updating the site" block. `apt` may not offer the .NET 10 runtime on every Ubuntu release; the runbook says how to detect that and where to get it instead.
- **Revisit if:** You deploy often (add a deploy script or CI) or move to containers / a managed platform.
- **Learn more:** `docs/LAUNCH.md`, `deploy/nginx.conf`, `docs/SECURITY.md`.

## 025 – Azure database size: Burstable B1ms (free tier), fall back to B2s
- **Date:** 2026-12-01
- **Status:** Asked user · Superseded by 044
- **Context:** The Azure PostgreSQL server `cityguidedb` (resource group `city-rg`) was on Standard_B2s, which the Azure free account does not cover. A first resize attempt hung for about 45 minutes, then timed out and rolled back by itself. The server was then stopped.
- **Options considered:** A – keep it stopped (Azure restarts it by itself after 7 days, still on B2s) / B – start it on B2s (costs money) / C – start it, then resize to B1ms.
- **Decision:** C. If the resize had failed, the rule was not to retry, but to keep running on B2s. On the second attempt the resize succeeded: Ready on Standard_B1ms, 32 GB storage, and the site's `/healthz` returns 200.
- **Why:** B1ms (1 vCore, 2 GB RAM) is the size the free account covers (750 h/month), and it is enough for the site's current traffic.
- **Trade-offs:** Half the CPU and RAM of B2s. Burstable sizes slow down if they run busy for a long time. Resizing restarts the server (a few minutes of downtime). From a script, `az postgres flexible-server update` needs `--yes`, or it stops at a y/n question.
- **Revisit if:** Database CPU stays high or pages get slow, or after the free-account period ends.
- **Learn more:** Glossary "Burstable tier / SKU".
## 026 – Separate frontend: React 19 + TypeScript on Cloudflare, .NET becomes an API
- **Date:** 2026-12-09
- **Status:** Asked user
- **Context:** The owner wants the frontend separate from the server: the hosting plan is small, and the frontend should be hosted on Cloudflare. A load test (2026-12-09, one CPU core, 500 simulated users at once) showed both setups handle that load with no errors and ~160 MB RAM, but a JSON API costs about half the CPU of a Razor HTML page (~1,900 vs ~900 requests/second at full load).
- **Options considered:** A – keep Razor, add a React admin only / B – React with server rendering on Cloudflare Workers / C – Astro on Workers / D – plain React SPA (Vite) on Cloudflare Pages.
- **Decision:** B. React 19 + TypeScript (owner's choice), using React Router 8 in framework mode so pages are rendered on Cloudflare Workers (Claude's recommendation). The .NET app keeps the database, rules, security and admin login, and serves only a JSON API at `api.<domain>`.
- **Why:** Rendering moves off the small server; the HTML still arrives complete, so SEO stays as good as today (option D would show Google an empty page). React is the most widely used choice, and the API can serve a mobile app later.
- **Trade-offs:** A big rewrite (~25 public and admin pages), two deploys instead of one, an extra network hop (Cloudflare → server, ~20–80 ms), and the Workers free plan's 10 ms CPU limit per request (paid plan $5/month if pages exceed it). Rate limits must use the real visitor IP forwarded by the Worker.
- **Revisit if:** Workers' CPU limit or cost becomes a problem, or SEO drops after the switch.
- **Learn more:** Glossary "SSR", "SPA", "Load test"; `docs/frontend-plan.md`.

## 027 – JSON API v1: read-only first, locked to our frontend with a shared key
- **Date:** 2026-12-11
- **Status:** Accepted
- **Context:** Phase 1 of `docs/frontend-plan.md`. The Cloudflare frontend needs the site's data as JSON, while the Razor site keeps running until the switch.
- **Options considered:** A – open public API / B – API answers only requests with a secret key from our Worker / C – Cloudflare-only network rules (mTLS, IP lists).
- **Decision:** B. Read-only endpoints under `/api/v1` (site, areas, home, directory, category, place, search, properties, suggestions). `FrontendGate` refuses `/api` calls without the `X-Frontend-Key` header (403); with the key it trusts `X-Visitor-IP` as the visitor's address, so the per-IP rate limits keep working behind the Worker. No key configured: API off (404) in production, open in Development. The category and search queries moved to `Services/DirectoryQueries.cs`, used by both the pages and the API. Responses are separate records (`Api/ApiModels.cs`), never the database entities, and carry ready-made texts (opening hours, prices, "منذ ...", WhatsApp links). Enums are sent as names ("Rent"). Forms and admin come in later steps.
- **Why:** An open API would let anyone copy every phone number as JSON, getting around the directory limits. A shared key is simple and works from Workers; Cloudflare's own headers can't carry the visitor IP for Worker subrequests. Prepared texts keep the rules in one place (C#).
- **Trade-offs:** The key must be kept secret and rotated by hand (change it on server and Worker together). JSON responses are a bit bigger because of the prepared texts. Unknown API paths and errors return a plain JSON/empty body, not the friendly HTML pages.
- **Revisit if:** Another client (mobile app) needs the API: give it its own key or real API authentication.
- **Learn more:** Glossary "Shared secret", "DTO", "Middleware", "Minimal API"; `Api/FrontendGate.cs`, `tests/CityGuide.Tests/ApiTests.cs`.

## 028 – Microsoft.AspNetCore.OpenApi 10.0.13 for the API description
- **Date:** 2026-12-11
- **Status:** Accepted
- **Context:** The TypeScript frontend should get its types from the API instead of copying them by hand.
- **Options considered:** A – Microsoft.AspNetCore.OpenApi (Microsoft's built-in generator) / B – Swashbuckle / C – hand-written TypeScript types.
- **Decision:** A. The document is served at `/openapi/v1.json` in Development only; the frontend will generate its types from it.
- **Why:** First-party, matches the .NET 10 version, no extra UI; Swashbuckle is no longer the default in .NET templates. Hand-written types drift from the API without anyone noticing.
- **Trade-offs:** No built-in "try it" web page (not needed: tests cover the endpoints). The document is not available in production.
- **Revisit if:** Someone outside the project needs to read the API description online.
- **Learn more:** Glossary "OpenAPI".

## 029 – Update Microsoft packages to 10.0.16 to fix two Identity security holes
- **Date:** 2026-12-11
- **Status:** Accepted
- **Context:** The build warned that the login library (ASP.NET Core Identity) 10.0.13 has two known security holes, both fixed in 10.0.16. The serious one (HIGH, GHSA-fq9x-gv3c-8fxr) lets anyone send a specially crafted email/username to the login page and make the server burn CPU (a "denial of service"). This applies to us: `/admin/login` is public, and Identity tidies up ("normalizes") the typed email before checking it. The other (moderate, GHSA-47j5-f64q-w7xc) is about passkeys, which we don't use (we use password + authenticator-app code), so it doesn't affect us in practice.
- **Options considered:** A – update only the Identity package / B – update every Microsoft 10.0.x package together / C – ignore the warnings until after launch.
- **Decision:** B. Identity, EF Core Design, EF Core InMemory, OpenApi (added in decision 028) and Mvc.Testing all moved to 10.0.16. Npgsql stays at 10.0.3 (it is a different vendor's package and works with any EF Core 10.0.x).
- **Why:** Patch releases (the last number) contain only fixes, so the risk is low. Keeping all Microsoft packages on the same number avoids mixing versions. The build is clean and all tests still pass.
- **Trade-offs:** None in code. But the server matters too: both holes are also in the ASP.NET Core runtime installed on the machine, so the server must run runtime **10.0.16 or newer** (`dotnet --list-runtimes`; update with `sudo apt update && sudo apt upgrade`).
- **Revisit if:** The build shows a new NU1902/NU1903 warning. That means another known security hole; update to the newest 10.0.x again.
- **Learn more:** `src/CityGuide.Web/CityGuide.Web.csproj`, `tests/CityGuide.Tests/CityGuide.Tests.csproj`, glossary "NuGet package", "Normalization".

## 030 – Frontend project setup: Cloudflare's React Router template, npm, the existing CSS, Vitest
- **Date:** 2026-12-11
- **Status:** Accepted
- **Context:** Phase 2 of `docs/frontend-plan.md`: a working skeleton of the new frontend, with the home page end to end.
- **Options considered:** Template: A – Cloudflare's official React Router template (`npm create cloudflare`) / B – set up Vite + React Router by hand. Styling: A – reuse `site.css` as is / B – the template's Tailwind. Package manager: npm / pnpm. Tests: Vitest / none yet.
- **Decision:** Cloudflare's template in `frontend/`, with Tailwind and the demo page removed. `site.css` is copied in unchanged, so both sites look the same (checked side by side, desktop and phone). npm, because most guides use it. TypeScript types for the API are generated from `/openapi/v1.json` (`npm run api:types`) and committed. Vitest for unit tests. Icons, header, footer, bottom bar and the place/property cards were ported from the Razor files one-to-one.
- **Why:** The template already wires the Worker, the Vite build and server rendering correctly for Cloudflare. Rewriting the CSS would change the look and slow the move down for no gain. Committing the generated types means building never needs the API running.
- **Trade-offs:** Two copies of `site.css` until the Razor pages are removed (Phase 5): a style change before then must be made in both. pnpm would install faster.
- **Revisit if:** The styles start to drift between the two copies, or the CSS becomes hard to manage as React components grow.
- **Learn more:** `frontend/README.md`; glossary "Worker (Cloudflare)", "Loader", "Hydration", "Vite".

## 031 – How the Worker calls the API: server-only module, forwarded visitor details, strict JSON numbers
- **Date:** 2026-12-11
- **Status:** Accepted
- **Context:** Every page loads its data from the .NET API inside the Worker, and the API must still see the real visitor (decision 027).
- **Options considered:** A – one server-only helper (`app/lib/api.server.ts`) that every loader uses / B – fetch in each page / C – call the API from the browser.
- **Decision:** A. It reads `API_URL` and the `FRONTEND_KEY` secret from the Worker's environment, and sends the key, the visitor's IP (Cloudflare's `CF-Connecting-IP`), their User-Agent and only the `cg.votes` cookie (never the admin or other cookies). API answers map to the same page answers: 404 → 404, 403 (bot filter) → 403, 429 → 429, anything else → error page. The API now writes numbers only as JSON numbers (`NumberHandling.Strict`), so the generated types say `number`, and property cards also carry `telLink`.
- **Why:** One place for the secret and the forwarding rules; the `.server` file name keeps the key out of browser code (checked in the build output). Calling from the browser would expose the key.
- **Trade-offs:** Each page view is one or two extra server-to-server calls (Worker → API). The API no longer accepts numbers sent as text; nothing used that.
- **Revisit if:** Pages make many API calls each (combine them into one endpoint), or the API gets other clients.
- **Learn more:** `frontend/app/lib/api.server.ts`, `frontend/app/lib/api-headers.ts` and its tests.

## 032 – Razor pages are frozen; the next deploy is the new frontend + API
- **Date:** 2026-12-12
- **Status:** Asked user
- **Context:** The Razor site is live. The owner said they will not deploy the Razor version again and there is no need to keep it working while the frontend is built.
- **Options considered:** A – keep the Razor pages updated next to the new pages until the switch / B – freeze them: use them only as the reference for porting, then delete them in Phase 5.
- **Decision:** B. New work goes into `frontend/` and the API only. Razor pages are not updated or compared anymore. Deleting them (Phase 5) still gets a short confirmation first because it is a large removal. The .NET API, business rules, admin login and tests keep working.
- **Why:** Keeping two sites in sync doubles the work for a version that will never be deployed again.
- **Trade-offs:** The next deployment must include everything at once (Worker, API, DNS changes), so it is bigger than small step-by-step releases. Until Phase 4 is done, the admin area exists only in the old Razor pages.
- **Revisit if:** A fix is needed on the live site before the new version is ready.
- **Learn more:** `docs/frontend-plan.md`.

## 033 – Worker passes photos, manifest, robots.txt and sitemap through to the API
- **Date:** 2026-12-12
- **Status:** Accepted
- **Context:** The new pages run on the Worker, but uploaded photos (`/uploads/...`), `/site.webmanifest`, `/robots.txt` and `/sitemap.xml` are produced by the .NET app. Visitors and search engines must keep finding them on the main domain.
- **Options considered:** A – the Worker forwards these addresses to the API unchanged / B – give photos their own address (e.g. the API's or a storage bucket) and rewrite all links / C – rebuild manifest, robots and sitemap in TypeScript.
- **Decision:** A, in `frontend/workers/app.ts` with the list in `app/lib/passthrough.ts` (GET/HEAD only, status and caching headers kept). The sitemap now always writes full addresses (it wrote `/...` when `Site:BaseUrl` was empty). In production `Site__BaseUrl` must be the public frontend address, not the API's.
- **Why:** No duplicate logic, no link changes, and the photos keep their long cache headers (Cloudflare can cache them).
- **Trade-offs:** Photos travel Cloudflare → server on a cache miss, so the server still serves them. Moving photos to cheap storage (R2) later would remove that load.
- **Revisit if:** Photo traffic becomes a noticeable part of the server's work.
- **Learn more:** Glossary "Pass-through (proxy)".

## 034 – Public forms go through the Worker: JSON POST endpoints, spam token passed on, vote cookie set by the Worker
- **Date:** 2026-12-12
- **Status:** Accepted
- **Context:** Phase 1/3 of `docs/frontend-plan.md`: the forms (first: suggestions) must work from the new frontend, and the spam check (Turnstile) and the one-vote-per-device cookie must keep working.
- **Options considered:** A – the browser posts to a Worker action, which calls a JSON endpoint of the API / B – the browser posts straight to the API (needs CORS, exposes the key) / C – move the spam check and the cookie logic into the Worker.
- **Decision:** A. `POST /api/v1/suggestions` (body: text + Turnstile token; 204, or 400 with a message for the visitor) and `POST /api/v1/suggestions/{id}/vote` (returns whether the visitor now has the vote, and the new cookie value). The Worker shows the Turnstile widget (the public site key now comes in `/api/v1/site`), forwards the token, and sets the `cg.votes` cookie from the value the API returns (HttpOnly, 1 year). The API verifies the token with Cloudflare, including the visitor's IP. The rate limits for suggestions apply to these endpoints too. Same rules and texts as the Razor page, one copy (C#).
- **Why:** Same pattern as the read endpoints: the browser only talks to the Worker, the secret key never reaches it, and no security decision is made in TypeScript. The other forms (add place/property, reports) will follow this shape.
- **Trade-offs:** Every form needs three pieces (API endpoint, Worker action, page). The Worker must pass the cookie both ways.
- **Revisit if:** A mobile app needs the same endpoints (give it its own key or real API login).
- **Learn more:** Glossary "Turnstile", "Action (React Router)"; `Api/PublicApi.cs`, `frontend/app/routes/suggestions.tsx`.

## 035 – Forms with photos: the Worker re-sends the multipart form; the API reads the fields by hand
- **Date:** 2026-12-13
- **Status:** Accepted
- **Context:** Add place, add property and the report forms must work from the new frontend, including photo uploads (up to 10 photos of several MB each), with the same rules as the Razor forms.
- **Options considered:** A – the browser posts to a Worker action, which forwards the same fields and files to the API as multipart / B – upload photos straight from the browser to the API or to storage (needs CORS or signed upload addresses) / C – bind the form with the framework's [FromForm] model binding in the API.
- **Decision:** A for the transport. In the API (`Api/FormsApi.cs`) the fields are read by hand from the form and put into the same `PlaceInput` / `PropertyInput` classes the Razor pages use, then validated with the same rules (`Validator`). Refusals are `400 { error, fields: { name: message } }` with camelCase field names, so each page shows the message next to its field. The spam check runs after the field checks, and photos are only saved when everything else is valid (as before). Endpoints: `POST /places` (also corrections, with `editOf`), `POST /properties`, `POST /places/{id}/report` (also «remove my number»), `POST /properties/{id}/report`, plus `GET /forms/place`, `/forms/property`, `/places/{id}/form` for the pickers and the correction pre-fill.
- **Why:** Same pattern as decision 034, no CORS, the secret key stays on the server. Reading the fields by hand avoids the framework's form-binding rules for minimal APIs (antiforgery, enum and time parsing surprises) and keeps the validation texts identical to the Razor pages.
- **Trade-offs:** Photos travel browser → Worker → API (twice over the network); the Worker's free plan has request-size limits (check with real photos before launch). Like the Razor forms, the custom rules (phone number format) only run once the basic rules pass, so a visitor may fix errors in two rounds.
- **Revisit if:** Uploads are slow or hit Worker limits: then let the browser upload straight to storage (R2) with a signed address.
- **Learn more:** Glossary "Multipart form"; `tests/CityGuide.Tests/FormsApiTests.cs`, `frontend/app/lib/forms.server.ts`.

## 036 – Admin in the new frontend: the API's own login cookie, relayed by the Worker
- **Date:** 2026-12-13
- **Status:** Asked user
- **Context:** Phase 4 of `docs/frontend-plan.md`. The admin area must move to the new frontend without weakening the login (password, authenticator code, recovery codes, lockout).
- **Options considered:** A – cookie via Worker: the API keeps its existing ASP.NET Identity login and cookie, the Worker passes the login steps to the API and relays the cookie / B – token sessions issued by the API and kept by the Worker / C – leave the admin in Razor on its own subdomain.
- **Decision:** A (chosen by the owner), in slices. Slice 1: login + 2-step code + logout, and the review queue (dashboard, approve/reject, renew/close, resolve reports, hide a place for a removal request). `/api/v1/admin/*`: the login endpoints are open (rate limited like before), everything else needs the signed-in admin and answers 401 otherwise (the cookie handler no longer redirects API calls to a login page). The Worker forwards only three cookies to admin calls (`cg.admin`, and the two small 2-step ones) and only on admin pages, relays the API's Set-Cookie to the browser (HttpOnly, SameSite=Strict, Secure in production, as before), refuses a POST whose Origin is another site, and only returns to addresses under /admin after login. The actions call the same `Moderation` service as the Razor queue, so rules and the admin log are unchanged.
- **Why:** Reuses the tested login, lockout and recovery codes with no new session code. The browser still only talks to the Worker, so no CORS. The shared key still gates the whole API; the admin cookie is a second lock.
- **Trade-offs:** The Worker handles the session cookie (it never reads or stores it, only passes it on). SameSite=Strict means a link from another site lands on the login page first. The admin pages still missing in the new frontend (places, properties, import, taxonomy, suggestions, settings, log, security) stay in Razor until ported.
- **Revisit if:** Another client (an app) needs admin access: then add real API tokens.
- **Learn more:** Glossary "HttpOnly cookie", "CSRF"; `Api/AdminApi.cs`, `tests/CityGuide.Tests/AdminApiTests.cs`, `frontend/app/lib/api.server.ts` (`adminCall`).

## 037 – Admin places and properties: one set of form fields for public and admin, listing endpoints reuse the form readers
- **Date:** 2026-12-13
- **Status:** Accepted
- **Context:** Phase 4 slice 2: list, create, edit, photos, badges and delete for places and properties in the new admin.
- **Options considered:** A – reuse the public forms' field components and the API's form readers/validators for the admin editors / B – write separate admin forms / C – let the admin editor skip validation (it is the owner).
- **Decision:** A. `PlaceFields`, `PropertyDetailsFields` and `PropertyContactFields` (frontend) are used by the public add pages, the correction page and the admin editors; in the API `FormsApi.ReadPlace/ReadProperty/Validate/SaveImagesAsync` are shared by the public and the admin endpoints (`Api/AdminListingsApi.cs`). Admin rules stay as in Razor: a place the admin creates is published at once, a property waits unless «حفظ ونشر», uploaded photos are added to the existing ones up to the limit, every change is logged. Approving a suggested correction now answers with the id of the original place, so the page can open it.
- **Why:** One definition of "a valid place or property", so the public and admin forms cannot drift apart; less code to port and test.
- **Trade-offs:** The admin editor shows the submitter fields next to public ones (same as Razor). The shared components need a `key` on the form to refresh after saving.
- **Revisit if:** The admin editors need fields the public form must never show.
- **Learn more:** `frontend/app/components/PlaceFields.tsx`, `PropertyFields.tsx`; `tests/CityGuide.Tests/AdminApiTests.cs`.

## 038 – The rest of the admin area: small JSON endpoints per page, messages from the API, import kept by token
- **Date:** 2026-12-15
- **Status:** Accepted
- **Context:** Phase 4 slices 3-5 of `docs/frontend-plan.md`: suggestions, action log, settings, categories and areas, 2-step login security, and the CSV place import still lived only in Razor.
- **Options considered:** A – one small group of endpoints per page that call the same services/rules as Razor, each action answering with a short Arabic message / B – put the admin rules in the Worker (TypeScript) / C – keep the rare pages (security, import) in Razor until the end.
- **Decision:** A, all of them (`Api/AdminSiteApi.cs`, `AdminTaxonomyApi.cs`, `AdminSecurityApi.cs`, `AdminImportApi.cs`). Success and refusal texts are written once, in C#, and returned as `{ message }`; the Worker page shows them from the action's answer instead of putting text in the address (decision 036 style). The security endpoints are rate limited like the login, and turning 2-step login on returns the recovery codes once in the answer (the Worker relays the refreshed sign-in cookie, the codes stay in page memory only). The import keeps the checked file in the server's memory for 30 minutes under a random token: preview → confirm (token removed first, so a double click cannot import twice) → undo per batch. The CSV template is a download route in the Worker.
- **Why:** Same pattern as the earlier slices: the .NET app stays the only place with rules, the browser still only talks to the Worker, and the Razor pages remain a reference only (decision 032).
- **Trade-offs:** The import file is in memory on a single server (a restart or a second server loses the preview; the admin just uploads again). Uploads pass browser → Worker → API (2 MB limit, checked in both places by the API).
- **Revisit if:** The site runs on more than one API server (then keep the preview file in the database or storage).
- **Learn more:** Glossary "Preview token", "Resource route (React Router)"; `tests/CityGuide.Tests/AdminSiteApiTests.cs`, `AdminTaxonomySecurityTests.cs`, `AdminImportApiTests.cs`.

## 039 – The Worker keeps the site info for one minute
- **Date:** 2026-12-15
- **Status:** Accepted
- **Context:** Every page asked the API twice: once for the site info (name, contact, feature switches) and once for the page itself. That halves how many pages one IP address may open before the API's per-IP limit (100 per minute) answers 429, which hurts many mobile users who share one address.
- **Options considered:** A – keep a copy of the site info in the Worker's memory for 60 seconds / B – exclude `/api/v1/site` from the API's limits / C – raise the API limit.
- **Decision:** A (`frontend/app/lib/site-cache.ts`). Admin pages always read it fresh. Failures are never kept, and visitors arriving together share one API call.
- **Why:** Halves the API calls per page and makes pages faster, without weakening any limit.
- **Trade-offs:** A change in `/admin/settings` shows on public pages after up to one minute.
- **Revisit if:** The site info ever depends on the visitor.
- **Learn more:** Glossary "Memory cache", "Rate limiting".

## 040 – Security headers and a per-response script nonce in the Worker
- **Date:** 2026-12-15
- **Status:** Accepted
- **Context:** The Worker's pages had no security headers. The Razor site had a Content-Security-Policy, anti-framing, nosniff and no-store on admin pages. React Router writes inline scripts that differ on every page, so the Razor CSP's single fixed hash cannot work.
- **Options considered:** A – a fresh random nonce per response, passed to `<ServerRouter nonce>` / B – allow `'unsafe-inline'` scripts / C – no CSP.
- **Decision:** A (`frontend/app/entry.server.tsx`, `app/lib/security-headers.ts`). Same rules as Razor, plus `blob:` images for the photo previews in the forms. Razor's CSP left that out, so its previews were probably blocked. The CSP is off in development, where Vite injects its own scripts.
- **Why:** Keeps the same protection the Razor site had. Only scripts the Worker wrote itself can run.
- **Trade-offs:** A custom `entry.server.tsx` to keep in step with React Router upgrades.
- **Revisit if:** A third-party script is added (its domain must be added to `script-src`).
- **Learn more:** Glossary "Content-Security-Policy (CSP)", "Nonce"; `frontend/scripts/smoke.mjs` checks every page.

## 041 – The API runs on SmarterASP.NET (IIS): the app guards the API host itself
- **Date:** 2026-12-15
- **Status:** Asked user
- **Context:** The owner chose SmarterASP.NET (Windows, IIS shared hosting) for the .NET API, and Cloudflare Workers for the pages. The existing runbook assumed a Linux server with nginx in front, and nginx did three jobs: hide the old pages, limit request sizes, and set a trustworthy X-Forwarded-For.
- **Options considered:** A – SmarterASP.NET, with those jobs moved into the app and `web.config` / B – keep the Linux VPS plan (`docs/LAUNCH.md`).
- **Decision:** A. `Frontend:ApiOnly=true` makes the app answer only the API, photos, sitemap, robots.txt, manifest and `/healthz` (`Api/ApiHostFilter.cs`). `ReverseProxy:TrustForwardedHeaders=false` stops visitors faking their address with X-Forwarded-For. `web.config` raises IIS's upload cap to 100 MB, while each endpoint still sets its own smaller limit. Secrets go in `appsettings.Production.json`, which lives only on the server.
- **Why:** The owner already has the hosting account. Everything that protects the API stays in the .NET code, where it's tested.
- **Trade-offs:** No nginx layer in front of the API, so limits rely on the app and Cloudflare. Shared hosting can idle the app (uptime pings keep it awake). The app must reach Azure PostgreSQL over port 5432 from SmarterASP.NET, which isn't verified yet.
- **Revisit if:** SmarterASP.NET blocks the outgoing database connection, or the site outgrows shared hosting.
- **Learn more:** `docs/SWITCHOVER.md`; tests in `tests/CityGuide.Tests/ApiTests.cs` ("SmarterASP.NET" section); glossary "IIS", "X-Forwarded-For".

## 042 – Switch with a Worker route, not by moving DNS
- **Date:** 2026-12-15
- **Status:** Accepted
- **Context:** Phase 5 must move `example.com` from the old site to the Worker, with a quick way back.
- **Options considered:** A – a Worker **route** `example.com/*` on the existing proxied DNS record / B – a Worker **custom domain** (the DNS record is replaced by the Worker) / C – change the A record.
- **Decision:** A (`routes` in `frontend/wrangler.jsonc`, commented until the switch). The API gets its own name, `api.example.com`, proxied by Cloudflare with SSL Full (strict).
- **Why:** Adding or deleting a route takes seconds and needs no DNS wait, so rollback is one click. The old site's DNS record stays untouched until the Razor pages are removed.
- **Trade-offs:** The main domain needs a proxied DNS record even though the Worker answers everything.
- **Revisit if:** The old site is gone for good. A custom domain is then slightly simpler.
- **Learn more:** Glossary "Worker route"; `docs/SWITCHOVER.md` steps 6 and Rollback.

## 043 – Deploy from the terminal with two PowerShell scripts (Web Deploy for the API, Wrangler for the Worker)
- **Date:** 2026-12-18
- **Status:** Accepted
- **Context:** The owner wants to deploy from the terminal, not by uploading files by hand. The API goes to SmarterASP.NET (IIS), the pages to a Cloudflare Worker (decision 041).
- **Options considered:** A – Web Deploy (`msdeploy.exe`, already installed on the owner's PC; SmarterASP.NET supports it) / B – FTP upload with `curl.exe` / C – Visual Studio's Publish button.
- **Decision:** A, in `deploy/deploy-api.ps1`, and `deploy/deploy-frontend.ps1` for the Worker. Both run the tests first and check the result at the end (`/healthz`, smoke test). Addresses and user names live in `deploy/deploy.settings.json` (git-ignored). Passwords are asked for each run and never stored. Web Deploy runs with AppOffline (no locked files), DoNotDelete, and skips for `appsettings.Production.json`, `App_Data` and `logs`. The Worker script passes `API_URL` and, once `"Live": true`, the route of decision 042 on the command line, so `wrangler.jsonc` needs no edits. `npm run deploy` now refuses and points to the script.
- **Why:** Web Deploy copies only changed files and protects server-only files by rule. FTP can do neither, so one wrong upload could overwrite the server's secrets or delete photos. Tested locally against a stand-in folder: photo, settings file and extra file all survived.
- **Trade-offs:** Windows-only scripts. The Web Deploy password is briefly visible in the PC's process list while the upload runs. Publishing also drops the Linux/Mac image libraries (about 140 MB down to 41 MB).
- **Revisit if:** Deploys move to CI (GitHub Actions), or the API leaves IIS.
- **Learn more:** Glossary "Web Deploy (msdeploy)"; `docs/SWITCHOVER.md` ("The two deploy scripts").

## 044 – Database on SmarterASP.NET (PostgreSQL), starting empty
- **Date:** 2026-12-18
- **Status:** Asked user
- **Context:** The API moves to SmarterASP.NET (decision 041). The database was on Azure PostgreSQL, so every query would cross the internet, and SmarterASP.NET would have to allow outgoing connections to port 5432. SmarterASP.NET offers PostgreSQL itself.
- **Options considered:** A – database on SmarterASP.NET, next to the API / B – keep Azure PostgreSQL. For the data: copy the live data with pg_dump/pg_restore, or start empty.
- **Decision:** A, starting empty (owner's choice). On first start the app creates the tables, categories, placeholder districts and the admin account (from `Admin:Email`/`Admin:Password`, the password removed afterwards). Places come in through `/admin/import`, on the `workers.dev` address before the switch. No code change: the schema uses no PostgreSQL extensions.
- **Why:** API and database in the same data center make every page faster, remove the firewall and port 5432 risk, and keep everything in one place. The old site and its Azure database stay untouched until the switch, so rollback stays simple.
- **Trade-offs:** No Azure point-in-time restore. Backups are now ours: `deploy/backup-database.ps1` (pg_dump to the owner's PC) plus the host's own backups if the plan has them. Content from the old site is not carried over.
- **Revisit if:** The shared database gets too slow or too small for the plan, or backups are missed.
- **Learn more:** `docs/SWITCHOVER.md` ("Backups", step 4b); glossary "pg_dump". Supersedes 025.

## 045 – One local `.env.smarter` for all deploy settings, written into web.config; folder paths relative to the site
- **Date:** 2026-12-18
- **Status:** Accepted
- **Context:** Decision 043 kept the API's secrets in an `appsettings.Production.json` uploaded by hand with File Manager, the deploy details in a separate JSON file, and asked for passwords on each run. The owner asked why the settings don't come from an env file. Their Edu project deploys to SmarterASP.NET that way and it works.
- **Options considered:** A – one git-ignored `.env.smarter` at the project root. The API settings (names with `__`) are written into the uploaded `web.config` as environment variables on every deploy, and Web Deploy reads the panel's `.PublishSettings` file (like Edu) / B – keep the hand-uploaded settings file.
- **Decision:** A. Same file format and names as Edu. The publish folder, whose `web.config` then holds the secrets, is deleted from the PC after each deploy. `deploy-frontend.ps1 -SetKey` pipes `Frontend__Secret` to Wrangler, so it's never shown. `backup-database.ps1` reads the database login from the connection string. Folder settings may now be relative to the site folder, so `Images__UploadPath=App_Data/uploads` and `DataProtection__KeysPath=App_Data/keys` work without the server's `h:\root\...` path, and the app creates both folders. The smoke test checks "old pages hidden on the API host" only with `--api-only`, after the switch.
- **Why:** One place for everything, nothing uploaded by hand, and a deploy can't lose or forget a setting. It's the same method in both projects. Tested locally: parsing (connection strings with `=`, Arabic, quotes), the `.PublishSettings` reading, escaping in `web.config`, and the published app creating `App_Data` and serving photos from it (while `App_Data/keys` answers 404).
- **Trade-offs:** Passwords now sit in one file on the PC (git-ignored; keep a copy in a password manager), and in `web.config` on the server. The default photo folder setting changed from `uploads` to `wwwroot/uploads` (same place).
- **Revisit if:** Deploys move to CI (secrets then go into the CI's secret store).
- **Learn more:** `deploy/env.smarter.example`, `deploy/common.ps1`; `tests/CityGuide.Tests/AppPathsTests.cs`. Updates 043.

## 046 – The API runs OutOfProcess on SmarterASP.NET
- **Date:** 2026-12-18
- **Status:** Accepted
- **Context:** The first deploy uploaded fine, but the site answered "503 Application Shutting Down" and wrote no log. The SmarterASP.NET panel (Application & Runtime → .NET Core Mode) says: "To host multiple ASP.NET Core apps, use OutOfProcess hosting model in all core apps." The owner's Edu API already runs InProcess on the same account.
- **Options considered:** A – City runs OutOfProcess (its own `dotnet` process behind IIS) / B – switch every app on the account, Edu included, to OutOfProcess / C – a second hosting account.
- **Decision:** A: `hostingModel="outofprocess"` in `src/CityGuide.Web/web.config`. Edu is not touched.
- **Why:** The smallest change that works. Verified: after the change the app started, ran all migrations on the empty database and `/healthz` said `ok`. Visitor addresses stay right, because IIS passes the real address to the app and the Worker's own `X-Visitor-IP` check (FrontendGate) is unchanged.
- **Trade-offs:** One extra local hop (IIS → the app's own process) per request, a few milliseconds. If Edu ever fails to start with City running, switch Edu to OutOfProcess too (option B).
- **Revisit if:** The site moves to its own server or a plan that hosts one app per account.
- **Learn more:** `deploy/deploy-api.ps1 -Diagnose` (turns on the startup log and downloads it); glossary "IIS".

## 047 – The frontend is browser-only: static files on Cloudflare Pages
- **Date:** 2026-12-18
- **Status:** Asked user
- **Context:** The pages were built on Cloudflare's servers by a Worker (decision 026) that held the secret `FRONTEND_KEY` and called the API. The owner's Edu project uses plain static files on Pages, and the visitor's browser calls the API. They wanted the same setup here and accepted an empty first page (data loads after the code runs).
- **Options considered:** A – React Router "SPA mode" (`ssr: false`): same 29 routes and components, data loaded in the browser (`clientLoader` / `clientAction`) / B – keep the Worker / C – rewrite as a plain Vite + React app.
- **Decision:** A. `npm run build` writes plain files to `frontend/build/client`; `deploy-frontend.ps1` uploads them with `wrangler pages deploy`. `app/lib/api.ts` is the browser's API client (`fetch` with `credentials: "include"`). Photos are shown through `photoUrl()` (API address + `/uploads/...`). `scripts/build-static.mjs` writes `_headers` (CSP with the hash of each inline script) and `robots.txt` after the build. The CSV template download became a button (SPA mode has no file-only routes). The one-minute site-info cache (039) stays, now per browser tab.
- **Why:** No server code to run or pay for, same method as Edu, and almost no change to the pages themselves.
- **Trade-offs:** Google sees place details only after the page's code runs (the first HTML is an empty shell). The API must be open to direct calls (decision 048). No server-side `<head>` tags, so link previews (WhatsApp, Facebook) show the generic title and image, not the place's. A 404 for an unknown address logs one harmless React hydration warning.
- **Revisit if:** Search traffic matters and Google does not index the places well. Then add prerendering for the main pages or go back to server rendering.
- **Learn more:** Glossary "SPA mode"; `frontend/app/lib/api.ts`, `frontend/scripts/build-static.mjs`. Supersedes 026, 039 (partly: the cache stays, per tab), 040 (headers now come from `_headers`) and 042 (the switch is a Pages custom domain, not a Worker route).

## 048 – The API is open to direct calls: CORS plus an Origin check
- **Date:** 2026-12-18
- **Status:** Asked user
- **Context:** A browser cannot keep a secret, so the shared key (decision 027) is gone. The API now gets calls straight from visitors' browsers on another site (`*.pages.dev`).
- **Options considered:** A – CORS for our own site, plus an `Origin` check on every state-changing request / B – keep a key (useless: it would be visible in the page's code) / C – only CORS.
- **Decision:** A. `Cors:AllowedOrigins` lists the allowed sites. `Api/OriginGuard.cs` refuses `POST/PUT/PATCH/DELETE` on `/api` whose `Origin` is not in that list; a request without `Origin` passes only if it carries no admin cookie. The `X-Frontend-Key` / `X-Visitor-IP` headers and `Frontend:Secret` were removed. Per-IP rate limits stay and now use the real client address (nobody can forge a header any more). The bot filter (scraper User-Agents) stays.
- **Why:** The Origin check is what protects the login and forms from other websites once cookies are sent cross-site (decision 049). Rate limits per IP were already the real protection against copying the directory.
- **Trade-offs:** Anyone can call the read-only API directly, within the rate limits. `Origin` is only sent by browsers, so this guards browsers, not scripts (scripts have no victim's cookies).
- **Revisit if:** Someone copies the directory despite the limits. Add Cloudflare Turnstile or WAF rules in front of the API.
- **Learn more:** Glossary "CORS", "Origin check"; `tests/CityGuide.Tests/CorsTests.cs`. Supersedes 027. Verify after the first deploy that IIS (OutOfProcess, decision 046) gives each request its real client IP: two different networks must not share one rate-limit bucket.

## 049 – Admin sign-in by cross-site cookie (`SameSite=None`)
- **Date:** 2026-12-18
- **Status:** Asked user
- **Context:** The admin pages (on `pages.dev`) call the API (on `itempurl.com`) from the browser. They are different sites, so the admin login cookie only travels if it is `SameSite=None; Secure`.
- **Options considered:** A – keep the existing cookie login and 2-step code, made cross-site (like Edu CMS) / B – a token kept in the page (`localStorage`), sent as a header / C – wait for an own domain so both are on one site.
- **Decision:** A. In production the admin cookie (`cg.admin`), the two 2-step cookies and the vote cookie (`cg.votes`, now set by the API itself) are `SameSite=None; Secure; HttpOnly`. `Cookies:CrossSite` switches this (default on in production, off in Development, where both run on `localhost`). The Origin check (048) stops other sites from using these cookies.
- **Why:** No change to the login flow, the 2-step code or the lockout, and no secret stored where page scripts can read it.
- **Trade-offs:** Safari/iPhone blocks cross-site cookies, so the admin cannot sign in there until the site has its own domain (pages and API as sibling subdomains). Chrome is phasing in similar limits. Admin works in Chrome and Edge now.
- **Revisit if:** The own domain is ready: put the API on `api.<domain>` and set the cookies back to `Lax`/`Strict` (`Cookies__CrossSite=false`).
- **Learn more:** Glossary "SameSite"; `src/CityGuide.Web/Api/OriginGuard.cs` (`CrossSiteCookies`).

## 050 – Image files sit behind a small storage interface (`IImageFiles`)
- **Date:** 2026-12-21
- **Status:** Accepted
- **Context:** Photos are saved on the SmarterASP.NET disk. The owner wants them in Cloudflare R2 (decision 051), but the resize/WebP code, the callers and the tests should not change.
- **Options considered:** A – an interface with two implementations (disk, R2), chosen by `Images:Storage` / B – rewrite `ImageStore` for R2 only / C – a separate sync job that copies the folder to R2.
- **Decision:** A. `ImageStore` still decodes, rotates and encodes the image; it then hands the two finished files (`{name}.webp`, `{name}_t.webp`) to `IImageFiles.PutAsync`. `Delete` now returns true/false so a caller (the cleanup job, decision 052) can tell a failed removal and retry. `ImageStore.UrlPrefix` is `/uploads` for the disk and the public bucket address for R2.
- **Why:** Local development and tests keep using the disk with no cloud account, and there is one place that knows about storage.
- **Trade-offs:** Delete is synchronous (R2 delete waits for the network); fine for admin actions and a background job.
- **Revisit if:** A third storage is needed or deletes become slow.
- **Learn more:** `Services/ImageStore.cs`, `tests/CityGuide.Tests/ImageStoreTests.cs`.

## 051 – Photos are stored in Cloudflare R2 and served from the bucket's public address
- **Date:** 2026-12-21
- **Status:** Asked user
- **Context:** The API's disk on SmarterASP.NET is small and every photo downloads through the API's bandwidth. The owner already uses Cloudflare and asked for R2 (10 GB free per account, free downloads).
- **Options considered:** A – R2 with the free public `r2.dev` address / B – R2, with the API streaming each photo / C – stay on the SmarterASP.NET disk.
- **Decision:** A, chosen by `Images:Storage=r2` plus five `R2__` settings (account id, access key, secret, bucket, public address). `R2ImageFiles` uses the S3-compatible API (AWS SDK). The page's Content-Security-Policy lists the bucket address in `img-src` (built from `R2__PublicBaseUrl` by `deploy-frontend.ps1`). Starting the API with r2 and a missing setting stops with a message naming it. Disk stays the default for local work and tests.
- **Why:** Cloudflare serves the photos (fast, no load on the API), downloads cost nothing, and the free 10 GB holds many thousands of compressed photos.
- **Trade-offs:** The `r2.dev` address is meant for light use and Cloudflare may rate-limit it; for a busy site, put the bucket on a domain of your own (change `R2__PublicBaseUrl` and redeploy). The access key lives in `.env.smarter` and the server's `web.config`. A card must be on file at Cloudflare to enable R2. Only the request shape is tested without a network, so the first live upload is the real check.
- **Revisit if:** Traffic grows past what `r2.dev` allows, or photos should be private.
- **Learn more:** `deploy/env.smarter.example`, `Services/R2ImageFiles.cs`; decision 050.

## 052 – Properties have an admin-set time; when it ends they are deleted with their photos
- **Date:** 2026-12-21
- **Status:** Asked user
- **Context:** Properties were published for a fixed 30 days and then only hidden ("expired"). The owner wants short, admin-controlled listings and no leftovers: when the time ends, the property and its photos should go, so the database and the R2 bucket stay small.
- **Options considered:** A – an `AutoDelete` flag per property (default on): delete at the end / B – hide first, delete a week later / C – the advertiser picks the duration.
- **Decision:** A. The admin picks the days on approve/renew or when editing (default 14, range 1–365, the default itself editable in the admin settings). Advertisers choose nothing. A cleanup job (`ListingCleanup`, started by `ExpiryService` every 12 hours, `Listings:CleanupEveryHours`) deletes ended properties with `AutoDelete = true`: photos first, then the row, one admin-log line each. With the flag off the property is only marked "Expired". If a photo cannot be removed (R2 unreachable) the property stays and the next run retries, so no photo is orphaned. The number of photos per property is also an admin setting (default 5, 1–10). Places are not affected.
- **Why:** Matches the owner's wish for no hiding step and no manual cleanup, while the flag keeps a way to keep a listing.
- **Trade-offs:** Deletion is permanent, with no recycle bin: run `deploy/backup-database.ps1` before relying on it. An ended property can exist up to 12 hours after its end time, but public pages already hide it (`WherePubliclyVisible`). Closed (sold/rented) properties are not touched by the job.
- **Revisit if:** Someone loses a listing by mistake (add a grace period), or sold listings should also be cleaned.
- **Learn more:** `Services/ListingCleanup.cs`, `Domain/ListingRules.cs`, `tests/CityGuide.Tests/ListingCleanupTests.cs`.

## 053 – Wanted listings share the property table: a `Kind` field (Offer / Wanted)
- **Date:** 2026-12-21
- **Status:** Asked user · Partly superseded by 056 (what the properties list and home page show)
- **Context:** Properties could only be offers ("I have a property for sale/rent"). The owner wants visitors to also post what they look for ("I want to buy" / "I need to rent") and to filter for it, without changing the current look.
- **Options considered:** A – one new field `Kind` on `Property`, same table and screens / B – a separate "requests" table and pages / C – only a text note in the description.
- **Decision:** A. `Kind` is Offer (default) or Wanted, next to Purpose (Sale/Rent). For a wanted listing the price is the highest budget and the size the smallest ("حتى 900,000 جنيه", "من 100 متر"); photos are optional (an offer still needs one). Admin approval, days, AutoDelete and the photo limit are the same. The default list, home page, global search, similar listings and sitemap show **offers only**; wanted listings appear with the filter "مطلوب" (`?kind=Wanted`) and on their own page, which is `noindex`. Old pages and old forms send no kind, so they keep creating offers. Form fields were also levelled: hints sit under their input and single-line fields share one height.
- **Why:** The smallest change that reuses moderation, expiry, photos and filters, and leaves the existing offers untouched (migration default Offer).
- **Trade-offs:** Wanted listings reuse the price/size columns with another meaning, so a "price" filter means "budget" in that view. There is no automatic matching of wanted listings to offers yet.
- **Revisit if:** Wanted listings become many (add matching, alerts or their own page), or need fields that offers do not have.
- **Learn more:** `Domain/Enums.cs` (`ListingKind`), `Services/PropertySearch.cs`, `frontend/app/components/PropertyFields.tsx`.

## 054 – Input safety: one text cleaner at every door, escaping at output, and a hostile-input test suite
- **Date:** 2026-12-21
- **Status:** Accepted
- **Context:** The owner asked that every field that takes input is protected against injection. An audit of all entry points (public forms, reports, suggestions, search and filters, admin settings and lists, CSV import, photo uploads, addresses) showed: no raw SQL anywhere (Entity Framework sends every value as a parameter, and `LIKE` wildcards are escaped); no unsafe output in the new pages (React escapes text; the only `dangerouslySetInnerHTML` renders fixed icon shapes; the structured-data script is valid JSON with `<` escaped); map links must start with `https://`; photos are decoded and re-encoded as WebP under random names, so a disguised file is refused; a visitor cannot set admin-only fields (status, featured, verified, expiry). Gaps found: control characters were stored as typed (a NUL makes PostgreSQL fail with a server error, so a visitor could cause 500 errors; direction-override characters can make text display backwards to hide what it says; a line break inside a one-line field), and search words had no length cap.
- **Options considered:** A – clean text centrally as it enters (and keep escaping at output) / B – HTML-sanitise (strip tags) every text on entry / C – only fix the single failing fields.
- **Decision:** A. \`Services/TextClean.cs\` removes NUL and other control characters, direction overrides/isolates, the byte-order mark and broken surrogate pairs. Every JSON body is cleaned as it is read (\`CleanStringConverter\`), form fields go through \`FormsApi.Text\` (one line) or \`Block\` (descriptions keep their line breaks), search text is cleaned and capped (200 characters, 5 words, 50 characters each), and a NUL in the address or query string is answered 400 at the door. Text is deliberately NOT HTML-stripped: it is stored as written and escaped where it is shown, so a place called "A & B <C>" stays correct and nothing depends on a sanitiser catching every trick. \`tests/CityGuide.Tests/InjectionTests.cs\` throws 15 hostile payloads (SQL, script/markup, CR/LF, NUL, direction override, formulas, path tricks) at every input and checks: no server error, nothing else changed, stored text clean, output escaped, files not reachable.
- **Why:** The database protects itself against SQL injection by design (parameters); what was missing was cleaning of characters the database or the reader cannot safely handle. A central cleaner means a new field is protected without remembering to.
- **Trade-offs:** Stripped characters are silently dropped (never visible to honest users). The old Razor pages (frozen, not deployed) do not use the cleaner. A photo can still be up to 50 million pixels (about 200 MB to decode), which is the existing limit and is protected by the submit rate limit.
- **Revisit if:** A feature exports user data to a spreadsheet (then cells starting with = + - @ must be prefixed), shows user HTML (then a sanitiser is needed), or accepts new kinds of files.
- **Learn more:** Glossary "SQL injection", "XSS", "Parameterised query", "Direction override"; \`tests/CityGuide.Tests/InjectionTests.cs\`, \`TextCleanTests.cs\`.

## 055 – Photos are limited to 5 MB each, checked in the browser before the upload
- **Date:** 2026-12-21
- **Status:** Accepted
- **Context:** The server already refused a photo over its limit (8 MB), but only after the whole file had been uploaded, which wastes a visitor's mobile data. Phone photos are usually 2–5 MB, and the server shrinks each one to a small WebP anyway, so a high limit buys nothing. The owner suggested 4–5 MB.
- **Options considered:** A – 5 MB, checked in the form when the photos are picked, and again on the server / B – 4 MB / C – keep 8 MB.
- **Decision:** A. \`Images:MaxBytes\` defaults to 5 MB (change it with \`Images__MaxBytes\` in \`.env.smarter\`). The form options carry the limit (\`maxImageMegabytes\`), and the photo picker checks every pick at once: too big, not an image, or too many photos give a clear message and the choice is emptied so it cannot be sent by mistake (\`frontend/app/lib/images.ts\`). The server check stays as the real protection.
- **Why:** Faster feedback, no wasted uploads, and a smaller worst case per request (5 photos of at most 5 MB each).
- **Trade-offs:** A few very large phone photos (some 50-megapixel cameras) need to be resized by the visitor first; the message says how big the file was.
- **Revisit if:** Visitors often hit the limit (raise it, or resize the photo in the browser before sending).
- **Learn more:** \`Services/ImageStore.cs\` (\`ImageOptions\`), \`tests/CityGuide.Tests/FormsApiTests.cs\`.

(Also in this change: the "clean every JSON string" converter of decision 054 was replaced by a guard that refuses any request with a NUL character in its address, query or JSON body \`Api/NulGuard.cs\`, plus cleaning at the points that reach the database, because a global string converter broke the generated API description used for the frontend types.)

## 056 – Home page and properties list show offers and wanted listings together
- **Date:** 2026-12-22
- **Status:** Accepted
- **Context:** Decision 053 showed offers only by default. The properties list was then changed to show both kinds, but the home page still asked for offers only, so when only wanted listings were published the home page looked empty while the list had items.
- **Options considered:** A – both pages show both kinds / B – both pages show offers only / C – keep them different and explain it on the home page.
- **Decision:** A. The home page shows the 6 latest listings of either kind; the properties list shows both unless the filter picks one. Global search, similar listings and the sitemap keep the rules of 053.
- **Why:** Two pages that both say "properties" should not disagree. Wanted cards carry a "مطلوب" badge, so visitors can tell them apart.
- **Trade-offs:** Many new wanted listings can push offers out of the 6 places on the home page.
- **Revisit if:** That happens (then reserve places for offers, or give wanted listings their own section).
- **Learn more:** Glossary "Offer / Wanted"; `Api/PublicApi.cs` (`Home`), `Services/PropertySearch.cs`.

## 057 – "Install the app" button: always in the More menu, and a home page card every 30 days
- **Date:** 2026-12-22
- **Status:** Asked user
- **Context:** The browser's own "install this site" message shows once and then stays away, so visitors had no way to find it again.
- **Options considered:** A – menu item only / B – home page card only / C – both / D – a popup when the site opens.
- **Decision:** C. "نزّل التطبيق" is always in the "المزيد" menu; on phones a card on the home page (after the latest properties) shows during one visit, then stays away for 30 days. Both open the browser's install window, or show manual steps where there is none (iPhone, Facebook's browser). Both are hidden inside the installed app. The 30 days start when the card was really on screen, and are remembered in the visitor's browser only.
- **Why:** The menu item is there for those who look for it; the card tells the others without nagging. No API or database change.
- **Trade-offs:** The browser's own message no longer shows, because our button takes its place. The phone's bottom bar always has a "المزيد" tab now, so "اقترح ميزة" moved into it. An installed app is tied to its address: after a move to an own domain, people must install again.
- **Revisit if:** The site moves to its own domain, or few people install.
- **Learn more:** Glossary "Install prompt", "localStorage", "Web app manifest"; `frontend/app/lib/install.ts`, `frontend/app/components/Install.tsx`.

## 058 – The old Razor site is closed on the API host, and admin answers are never stored
- **Date:** 2026-12-22
- **Status:** Asked user
- **Context:** The pages moved to Cloudflare Pages, but the old site, with its own `/admin/login`, still answered on the API address. Two login pages mean two doors to guard, and the old forms lack the newer text cleaning (054).
- **Options considered:** A – switch it off with `Frontend__ApiOnly=true` / B – delete the Razor pages from the code / C – leave it.
- **Decision:** A. The API host answers only the API, photos, sitemap, robots.txt, manifest and `/healthz`; everything else is 404. Answers under `/api/v1/admin` now also say `Cache-Control: no-store`, like the admin pages.
- **Why:** One setting, already built and tested (041), and easy to undo.
- **Trade-offs:** No fallback site if the Pages site has a problem (set it back to false and deploy the API).
- **Revisit if:** The new site has been stable for some months (then delete the Razor code).
- **Learn more:** `Api/ApiHostFilter.cs`, `Services/SecurityMiddleware.cs`.

## 059 – Public API answers are compressed, and home/directory/districts are remembered for a minute
- **Date:** 2026-12-22
- **Status:** Accepted
- **Context:** JSON went out uncompressed, and every visit asked the database again for the same home page.
- **Options considered:** A – memory cache emptied by any save / B – only a time limit / C – let browsers or Cloudflare cache the API.
- **Decision:** A. `PublicCache` keeps the answers for 60 seconds, and a hook on every database save empties it. JSON is compressed (Brotli or gzip), except the admin API.
- **Why:** With only a time limit, an approved listing would seem missing for a minute. Emptying on every save, not only some, means nothing can be forgotten. Admin answers can hold secrets, and compressing secrets can leak them.
- **Trade-offs:** The cache lives in one app process; two servers would each have their own. Bulk updates that skip the normal save do not empty it (none are used). A listing that ends can stay on the home page up to a minute longer.
- **Revisit if:** The API runs on more than one server.
- **Learn more:** `Services/PublicCache.cs`; glossary "Memory cache", "Response compression".

## 060 – The font is served from our own site
- **Date:** 2026-12-22
- **Status:** Accepted
- **Context:** Every first visit had to connect to two Google servers before the Arabic font could load.
- **Options considered:** A – font files from the `@fontsource/ibm-plex-sans-arabic` package / B – keep Google Fonts / C – the phone's own font.
- **Decision:** A. Same font and weights, only the Arabic and Latin parts (`app/styles/fonts.css`). The two most used weights are preloaded. Google is removed from the security policy.
- **Why:** Fewer connections on slow data, and Google no longer sees our visitors.
- **Trade-offs:** One more package; font updates come with package updates.
- **Revisit if:** The font changes.
- **Learn more:** `frontend/app/root.tsx`, `frontend/scripts/build-static.mjs`.

## 061 – Loading bar, and a back button that really goes back
- **Date:** 2026-12-22
- **Status:** Accepted
- **Context:** On slow data a tap seemed to do nothing, and "back" on a property opened a fresh list without the filters or page number.
- **Options considered:** For back: A – go back in browser history when the visitor came from one of our lists / B – carry the list's address in the link.
- **Decision:** A thin bar at the top after 150 ms of loading. For back, A: cards mark their link, and `BackLink` goes back in history; a page opened directly gets a normal link to its list.
- **Why:** Going back in history also restores the scroll position, which B cannot.
- **Trade-offs:** After sending a report on the page, back opens the normal list, because the mark is gone.
- **Revisit if:** Visitors get lost with it.
- **Learn more:** `frontend/app/components/LoadingBar.tsx`, `BackLink.tsx`.

## 062 – Photos use little server memory, instead of a smaller file limit
- **Date:** 2026-12-22
- **Status:** Accepted
- **Context:** The hosting plan's memory is small (maybe 512 MB). A photo is unpacked in memory to be resized: a 2 MB file of 48 megapixels needed about 560 MB, and five sent together about 2,750 MB.
- **Options considered:** A – lower the limit from 5 MB to 3 MB / B – pay for 1 GB / C – open photos at a reduced size, one at a time.
- **Decision:** C, and the limit stays 5 MB. Also .NET's lower-memory garbage collector (`ServerGarbageCollection=false`).
- **Why:** Memory depends on the photo's width and height, not its file size, so A would refuse normal phone photos without protecting the server. Measured after C: about 60 MB for one photo, 75 MB for five together.
- **Trade-offs:** Photos sent at the same moment wait for each other (about half a second each on a PC). PNG files cannot be opened at a reduced size, so a very large PNG still needs a lot of memory for a moment.
- **Revisit if:** Many people upload at once and wait too long, or the plan gets more memory.
- **Learn more:** `src/CityGuide.Web/Services/ImageStore.cs`. Glossary: Garbage collector.
