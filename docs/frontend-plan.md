# Frontend separation plan

Written 2026-12-09. Decision 026: React 19 + TypeScript, rendered on Cloudflare Workers with

React Router 8 (framework mode); the .NET app becomes a JSON API. Versions on npm today:

> **Update 2026-12-18:** the Worker described below was replaced by a browser-only site on Cloudflare Pages (decisions 047-049):
> static files, the browser calls the API (CORS + Origin check, cross-site admin cookie). Parts about the Worker, the shared
> key and `X-Visitor-IP` are history.
react 19.3, react-router 8.5, vite 8.4, typescript 7.0, wrangler 4.172.

Sizes: **S** about 1-2 hours, **M** about half a day, **L** about a day.

## How it fits together

```
Visitor ──> yourcity.com (Cloudflare Worker: React Router renders the HTML)
                 │  server-to-server fetch, adds the visitor's real IP + a secret header
                 ▼
            api.yourcity.com (nginx → ASP.NET Core API on the small server)
                 │
                 ▼
            PostgreSQL (SmarterASP.NET, decision 044)
```

- The browser talks **only to the Worker**. Forms and admin actions go to React Router "actions",
  which call the API from the Worker. So: no CORS setup, and the admin login cookie stays on the
  main domain.
- The Worker sends `X-Visitor-IP` plus a shared secret header; the API trusts the IP only when the
  secret matches. Without this, every visitor looks like a Cloudflare address and the per-IP rate
  limits stop working.
- Turnstile checks, rate limits, moderation rules, image processing and admin 2-step login all stay
  in .NET. The frontend never makes a security decision on its own.

## Phase 0 – before starting (decide)
- Launch the current Razor site first, or wait for the new frontend? **Recommended: launch first.**
  The API is added next to the Razor pages, so nothing breaks while the frontend is built.
- Repo layout: a `frontend/` folder in this repo, next to `src/`. One place for issues and history.

## Phase 1 – JSON API in the .NET app (L)

**Status 2026-12-11:** read endpoints, key check, real visitor IP, OpenAPI and tests done (decisions 027, 028).
All public forms are done as API endpoints (decisions 034, 035): suggestions, add place/property with photos, reports and
removal requests, with Turnstile passed through the Worker. Admin endpoints are built with Phase 4.

- Minimal API endpoints under `/api/v1/` that reuse the existing `Services/` (queries, search,
  suggestions, moderation). Razor pages keep working alongside.
- An OpenAPI document; TypeScript types are generated from it, so frontend and API can't drift.
- Real-IP + secret-header middleware; the rate limits read the forwarded IP.
- Tests: xUnit tests for each endpoint (same style as today).

## Phase 2 – Frontend skeleton (M)

**Status 2026-12-11:** done locally (decisions 030, 031): `frontend/` project, API client and types, layout,
icons, cards, home page. It matches the Razor home page on desktop and phone, with and without properties.
Not done: the test copy on `*.workers.dev`. It needs `npx wrangler login` (yours), and the live server must
first run the new .NET version with `api.<domain>` and `Frontend__Secret` set.

- `frontend/`: React Router 8 + Cloudflare template, TypeScript strict, Arabic RTL layout.
- Reuse the current `site.css` as is (hand-written CSS, no UI library) so the look doesn't change.
- Deploy a preview to a `*.workers.dev` address; nothing public changes yet.

## Phase 3 – Public pages, one group at a time (L, several sessions)
1. ✅ Layout, home, emergency numbers (Phase 2)
2. ✅ Directory, category, place details (with JSON-LD, canonical, noindex rules), 2026-12-12. The place page's
   "report a mistake / remove my number" form moves to step 5 with the other forms.
3. ✅ Search with category chips and paging (`routes/search.tsx`), 2026-12-12
4. ✅ Suggestions (vote, add), 2026-12-12 (decision 034; the first form: API endpoints + Worker action + Turnstile widget)
5. ✅ Add place / add property forms (Turnstile), submitted page, report and «remove my number» forms, 2026-12-13 (decision 035)
6. ✅ Properties list and details, about, policy, 404 (the 404 page is the root error page), 2026-12-12. The listing "report a problem" form moves to step 5
- ✅ `/uploads/...`, `sitemap.xml`, `robots.txt`, `site.webmanifest`: the Worker passes them through (decision 033).
- Razor pages are frozen (decision 032): they are only the reference for porting.

## Phase 4 – Admin area (L)

**Status 2026-12-15: done** (decisions 036-038). Login + 2-step code + logout and the review queue (036); places and properties:
list, create, edit, photos, badges, delete (037); suggestions, action log, settings, categories and areas, 2-step login
security and the CSV import (038). Every admin page now exists in the new frontend, with API tests. Not checked on a real
server yet: that happens in Phase 5.

- Login + 2-step code, review queue, places, properties, import (preview/confirm), taxonomy,
  suggestions, settings, action log, security page.

## Phase 5 – Switch over (M)

**Status 2026-12-15: code ready, waiting for the owner's deploy steps.** Hosting: Cloudflare Worker for the pages,
**SmarterASP.NET** (IIS) for the API and its PostgreSQL database, starting empty (decisions 041, 044, asked user). Done in code: security headers + CSP nonce in
the Worker (040), the site-info cache that halves API calls per page (039), the API-only host mode and the forwarded-header switch
for IIS (041), `web.config`, the switch by Worker route (042), and a smoke-test script (`frontend/scripts/smoke.mjs`). All tests
pass (257 .NET, 33 frontend), and the full site was checked locally through the built Worker. **The step-by-step runbook is
`docs/SWITCHOVER.md`.** Deploys run from the terminal: `deploy/deploy-api.ps1` (Web Deploy to SmarterASP.NET) and
`deploy/deploy-frontend.ps1` (Wrangler), decision 043, with every setting in one local `.env.smarter` (decision 045); tested locally on 2026-12-18. Not done: everything on SmarterASP.NET and Cloudflare (needs the owner's accounts), and the Razor removal.

- DNS: `yourcity.com` → Worker (route), `api.yourcity.com` → SmarterASP.NET. (No nginx on IIS; see decision 041.)
- Check SEO (Search Console, Rich Results Test), speed on a real phone, Workers CPU time.
- Remove the Razor pages after a quiet week; the API keeps `/healthz`.
