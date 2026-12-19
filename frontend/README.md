# City Guide frontend

The pages of دليل المدينة: React Router 8 (SPA mode) + React 19 + TypeScript, built to **plain static files** for
Cloudflare Pages (decision 047). It has no server and no database: the visitor's browser asks the .NET JSON API
(`/api/v1`) for each page's data. See `../docs/frontend-plan.md` and `../docs/SWITCHOVER.md`.

## Run locally

1. Start the .NET app (from the repo root): `dotnet run --project src/CityGuide.Web --urls http://localhost:5172 --Database:InMemory=true --Database:SeedDemo=true`
   (Development already allows `http://localhost:5173` and `:4173` in `Cors:AllowedOrigins`.)
2. First time only, here in `frontend/`: `npm install`.
3. `npm run dev`, then open http://localhost:5173. The API address comes from `.env.development`.
4. To try the real static build: `npm run preview` (builds with `.env.preview`, serves http://localhost:4173).

## Commands

| Command | What it does |
|---|---|
| `npm run dev` | Local server with live reload |
| `npm run typecheck` | TypeScript check of the whole app |
| `npm test` | Unit tests (Vitest) |
| `npm run api:types` | Regenerate `app/lib/api-schema.d.ts` from the running .NET app's OpenAPI document. Run it after changing the API, and commit the result |
| `npm run build` | Static build into `build/client` (then `scripts/build-static.mjs` writes `_headers` and `robots.txt`) |
| `npm run preview` | Build for local use and serve it |
| `node scripts/smoke.mjs <site> <api>` | Checks a running site and its API (see the file's header) |

Deploy with `..\deploy\deploy-frontend.ps1`, not by hand.

## Where things are

```
app/root.tsx            page shell: <html dir="rtl">, header, footer, bottom bar, error page, loading shell
app/routes.ts           list of pages
app/routes/             one file per page (clientLoader = data from the API, clientAction = forms, meta = SEO tags, component = HTML)
app/components/         shared pieces: icons, place and property cards, site header/footer
app/lib/api.ts          the browser's API client (cookies included) and photoUrl()
app/lib/forms.ts        sends forms (photos too) to the API
scripts/build-static.mjs  after the build: _headers (CSP with script hashes) and robots.txt
scripts/smoke.mjs       smoke test of the pages and the API as a browser sees it
app/styles/site.css     copy of the .NET site's CSS, so both sites look the same until the switch
```

## Settings

- `VITE_API_BASE_URL`: the API's address, fixed at build time (`.env.development`, `.env.preview`; `deploy-frontend.ps1` sets it
  from `DEPLOY_API_URL`). There are no secrets in the frontend; the API lists this site in `Cors__AllowedOrigins__0`.
