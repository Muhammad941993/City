# City Guide frontend

The pages of دليل المدينة, rendered on Cloudflare Workers with React Router 8 + React 19 + TypeScript
(decision 026). It has no database: every page asks the .NET JSON API (`/api/v1`) for its data.
See `../docs/frontend-plan.md` for what is built and what comes next.

## Run locally

1. Start the .NET app (from the repo root): `dotnet run --project src/CityGuide.Web --urls http://localhost:5172 --Database:InMemory=true`
2. First time only, here in `frontend/`: `npm install`, then copy `.dev.vars.example` to `.dev.vars`.
3. `npm run dev`, then open the address it prints (usually http://localhost:5173).

## Commands

| Command | What it does |
|---|---|
| `npm run dev` | Local server with live reload |
| `npm run typecheck` | TypeScript check of the whole app |
| `npm test` | Unit tests (Vitest) |
| `npm run api:types` | Regenerate `app/lib/api-schema.d.ts` from the running .NET app's OpenAPI document. Run it after changing the API, and commit the result |
| `npm run build` | Production build |
| `npm run deploy` | Build and upload to Cloudflare (needs `npx wrangler login` first) |

## Where things are

```
app/root.tsx            page shell: <html dir="rtl">, header, footer, bottom bar, error page
app/routes.ts           list of pages
app/routes/             one file per page (loader = data from the API, meta = SEO tags, component = HTML)
app/components/         shared pieces: icons, place and property cards, site header/footer
app/lib/api.server.ts   calls the API (server only: holds the secret key)
app/lib/api-headers.ts  which headers go to the API (key, visitor IP, User-Agent, vote cookie)
app/styles/site.css     copy of the .NET site's CSS, so both sites look the same until the switch
```

## Settings

- `API_URL` (in `wrangler.jsonc`, or `.dev.vars` locally): address of the .NET API.
- `FRONTEND_KEY` (secret): same value as `Frontend__Secret` on the server. Set it on Cloudflare with
  `npx wrangler secret put FRONTEND_KEY`, never in a committed file.
