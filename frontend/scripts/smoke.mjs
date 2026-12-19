// Smoke test for a running City Guide: the static pages (Cloudflare Pages) and the API they call from the browser.
//
//   node scripts/smoke.mjs <site-url> [api-url] [--rate] [--api-only]
//
//   node scripts/smoke.mjs http://localhost:4173 http://localhost:5172            (local `npm run preview` + API)
//   node scripts/smoke.mjs https://cityguide-web.pages.dev https://xxx.itempurl.com
//   node scripts/smoke.mjs https://example.com https://api.example.com --rate     (also proves the rate limit works)
//
// The page checks read the files (the data is loaded by the browser, so there is nothing to render here); the API
// checks play the browser's part: they send the site's address as `Origin`, like a browser does.
// --api-only (Frontend__ApiOnly=true) also checks that the old Razor pages are gone from the API host.
// --rate sends ~30 quick searches to the API and expects a 429. It blocks YOUR address for about a minute.
// Exit code 0 = all checks passed. Read-only apart from one refused POST: it never submits a form or logs in.

const args = process.argv.slice(2);
const rate = args.includes("--rate");
const apiOnly = args.includes("--api-only");
const [site, api] = args.filter((a) => !a.startsWith("--")).map((u) => u?.replace(/\/$/, ""));
if (!site) {
  console.error("usage: node scripts/smoke.mjs <site-url> [api-url] [--rate]");
  process.exit(2);
}

const BROWSER = "Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Mobile Safari/537.36";
const FOREIGN = "https://evil.example";
const siteOrigin = new URL(site).origin;
const local = /^http:\/\/localhost[:/]|^http:\/\/127\./.test(site);
let failed = 0;

function check(ok, label, detail = "") {
  console.log(`${ok ? "PASS" : "FAIL"}  ${label}${!ok && detail ? `  -> ${detail}` : ""}`);
  if (!ok) failed++;
  return ok;
}

async function get(url, headers = {}, method = "GET") {
  const res = await fetch(url, { method, headers: { "User-Agent": BROWSER, ...headers }, redirect: "manual" });
  const body = await res.text();
  return { res, body };
}

/** One page of the site: the static shell answers 200 (Pages serves index.html for every path) with the security headers. */
async function page(path, { admin = false } = {}) {
  const { res, body } = await get(site + path);
  if (!check(res.status === 200, `${path} answers 200`, `got ${res.status}`)) return body;
  check(body.includes('dir="rtl"') && body.includes("<title>"), `${path} is the Arabic RTL shell`);
  if (!local) {
    // `vite preview` ignores the _headers file; on Cloudflare Pages it must be applied.
    check(res.headers.get("x-frame-options") === "DENY", `${path} cannot be framed`);
    check(res.headers.get("x-content-type-options") === "nosniff", `${path} has nosniff`);
    check((res.headers.get("content-security-policy") ?? "").includes("script-src"), `${path} has a Content-Security-Policy`);
    if (admin) {
      check(res.headers.get("cache-control") === "no-store", `${path} is never cached`);
      check((res.headers.get("x-robots-tag") ?? "").includes("noindex"), `${path} is not indexed`);
    }
  }
  return body;
}

console.log(`\nSite: ${site}`);
const home = await page("/");
check(/<script[^>]+src="[^"]*\.js"|<link[^>]+modulepreload/.test(home), "the shell loads the app's scripts");
await page("/places/1"); // deep link: Pages answers with the same shell (the SPA fallback)
await page("/directory");
await page("/admin/login", { admin: true });
{
  const csp = (await get(site + "/")).res.headers.get("content-security-policy");
  if (csp && api) check(csp.includes(new URL(api).origin), "the CSP allows calls to the API host", csp);
}
for (const p of ["/robots.txt", "/site.webmanifest", "/favicon.svg"]) {
  const { res } = await get(site + p);
  check(res.status === 200, `${p} is a static file`, `got ${res.status}`);
}
const robots = (await get(site + "/robots.txt")).body;
check(/Disallow: \/admin/.test(robots), "robots.txt keeps /admin out of search results");

if (api) {
  console.log(`\nAPI host: ${api} (called as a browser on ${siteOrigin})`);
  const health = await get(api + "/healthz", { "User-Agent": "uptime-check" });
  check(health.res.status === 200 && health.body.trim() === "ok", "/healthz says ok", `${health.res.status} ${health.body.slice(0, 40)}`);

  const ok = await get(api + "/api/v1/site", { Origin: siteOrigin });
  check(ok.res.status === 200, "the API answers a call from the site", `got ${ok.res.status}`);
  check(ok.res.headers.get("access-control-allow-origin") === siteOrigin, "…and allows this site's origin (CORS)", ok.res.headers.get("access-control-allow-origin") ?? "none");
  check(ok.res.headers.get("access-control-allow-credentials") === "true", "…with credentials (cookies)");

  const foreign = await get(api + "/api/v1/site", { Origin: FOREIGN });
  check(!foreign.res.headers.get("access-control-allow-origin"), "another site's origin gets no CORS permission", foreign.res.headers.get("access-control-allow-origin") ?? "");

  const pre = await get(api + "/api/v1/suggestions", { Origin: siteOrigin, "Access-Control-Request-Method": "POST", "Access-Control-Request-Headers": "content-type" }, "OPTIONS");
  check(pre.res.status === 204 || pre.res.status === 200, "the preflight (OPTIONS) of a form post is answered", `got ${pre.res.status}`);

  const forged = await get(api + "/api/v1/suggestions/1/vote", { Origin: FOREIGN }, "POST");
  check(forged.res.status === 403, "a POST naming another site is refused", `got ${forged.res.status}`);

  const bot = await get(api + "/api/v1/site", { "User-Agent": "python-requests/2.31", Origin: siteOrigin });
  check(bot.res.status === 403, "a scraper User-Agent is turned away", `got ${bot.res.status}`);

  if (apiOnly) {
    const oldPage = await get(api + "/directory");
    check(oldPage.res.status === 404, "the old Razor pages are not served on the API host", `got ${oldPage.res.status}`);
  }

  if (rate) {
    console.log("\nRate limit (search is limited per visitor address):");
    const codes = [];
    for (let i = 0; i < 30; i++) codes.push((await get(`${api}/api/v1/search?q=test${i}`, { Origin: siteOrigin })).res.status);
    check(codes.includes(429), "fast repeated searches get 429", codes.join(" "));
    check(codes[0] === 200, "the first searches were answered", codes.slice(0, 3).join(" "));
  }
}

console.log(failed ? `\n${failed} check(s) FAILED` : "\nAll checks passed");
process.exit(failed ? 1 : 0);
