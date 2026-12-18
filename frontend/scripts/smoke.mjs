// Smoke test for a running City Guide: the Worker's pages and, optionally, the API host behind it.
//
//   node scripts/smoke.mjs <site-url> [api-url] [--rate] [--api-only]
//
//   node scripts/smoke.mjs http://localhost:4173                                  (local build, `npm run preview`)
//   node scripts/smoke.mjs https://cityguide-frontend.ACCOUNT.workers.dev https://api.example.com
//   node scripts/smoke.mjs https://example.com https://api.example.com --rate     (also proves the rate limit works)
//
// --api-only (after the switch, Frontend__ApiOnly=true) also checks that the old Razor pages are gone from the API host.
// --rate sends ~30 quick searches and expects a 429 ("too many requests"). It blocks YOUR address for about a minute.
// Exit code 0 = all checks passed. Read-only: it never submits a form or logs in.

const args = process.argv.slice(2);
const rate = args.includes("--rate");
const apiOnly = args.includes("--api-only");
const [site, api] = args.filter((a) => !a.startsWith("--")).map((u) => u?.replace(/\/$/, ""));
if (!site) {
  console.error("usage: node scripts/smoke.mjs <site-url> [api-url] [--rate]");
  process.exit(2);
}

const BROWSER = "Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Mobile Safari/537.36";
let failed = 0;

function check(ok, label, detail = "") {
  console.log(`${ok ? "PASS" : "FAIL"}  ${label}${!ok && detail ? `  -> ${detail}` : ""}`);
  if (!ok) failed++;
  return ok;
}

async function get(url, ua = BROWSER, headers = {}) {
  const res = await fetch(url, { headers: { "User-Agent": ua, ...headers }, redirect: "manual" });
  const body = await res.text();
  return { res, body };
}

/** A rendered page: status, RTL layout, security headers, and every inline script carrying this response's nonce. */
async function page(path, expected = 200, { admin = false } = {}) {
  const { res, body } = await get(site + path);
  if (!check(res.status === expected, `${path} answers ${expected}`, `got ${res.status}`)) return body;
  check(body.includes('dir="rtl"'), `${path} is the Arabic RTL layout`);
  check(res.headers.get("x-frame-options") === "DENY", `${path} cannot be framed`);
  check(res.headers.get("x-content-type-options") === "nosniff", `${path} has nosniff`);

  const csp = res.headers.get("content-security-policy");
  const nonce = csp?.match(/'nonce-([^']+)'/)?.[1];
  if (site.startsWith("https://") || csp) {
    if (check(Boolean(nonce), `${path} has a CSP with a script nonce`, csp ?? "no CSP header")) {
      // JSON-LD blocks are data, never run, so the CSP does not apply to them.
      const inline = [...body.matchAll(/<script(?![^>]*\bsrc=)([^>]*)>/g)].map((m) => m[1]).filter((a) => !a.includes("application/ld+json"));
      const bad = inline.filter((attrs) => !attrs.includes(`nonce="${nonce}"`));
      check(bad.length === 0, `${path} every inline script carries the nonce (${inline.length})`, `${bad.length} without`);
    }
  }
  if (admin) {
    check(res.headers.get("cache-control") === "no-store", `${path} is never cached`);
    check((res.headers.get("x-robots-tag") ?? "").includes("noindex"), `${path} is not indexed`);
  }
  return body;
}

console.log(`\nSite: ${site}`);
const home = await page("/");
check(/<title>[^<]+<\/title>/.test(home), "home page has a title");

const directory = await page("/directory");
const categories = [...new Set([...directory.matchAll(/href="(\/directory\/[^"?#]+)"/g)].map((m) => m[1]))];
if (check(categories.length > 0, "directory links to a category")) {
  let place;
  for (const category of categories.slice(0, 6)) {
    const catBody = await page(category);
    place = catBody.match(/href="(\/places\/\d+[^"]*)"/)?.[1];
    if (place) break;
  }
  if (place) {
    const placeBody = await page(place);
    check(placeBody.includes("application/ld+json"), `${place} has structured data (JSON-LD)`);
    check(placeBody.includes('rel="canonical"'), `${place} has a canonical link`);
  } else console.log("SKIP  no place listed in the first categories");
}

await page("/search?q=%D8%B5%D9%8A%D8%AF%D9%84%D9%8A%D8%A9"); // "صيدلية"
await page("/about");
await page("/policy");
await page("/places/add");
await page("/this-page-does-not-exist", 404);
await page("/admin/login", 200, { admin: true });

const admin = await get(site + "/admin");
check([301, 302, 303, 307, 308].includes(admin.res.status) && (admin.res.headers.get("location") ?? "").includes("/admin/login"),
  "/admin sends a signed-out visitor to the login page", `${admin.res.status} ${admin.res.headers.get("location")}`);

for (const p of ["/robots.txt", "/sitemap.xml", "/site.webmanifest"]) {
  const { res } = await get(site + p);
  check(res.status === 200, `${p} is passed through from the .NET app`, `got ${res.status}`);
}
const sitemap = (await get(site + "/sitemap.xml")).body;
const firstLoc = sitemap.match(/<loc>([^<]+)<\/loc>/)?.[1];
if (firstLoc) console.log(`INFO  sitemap addresses start with ${new URL(firstLoc).origin} (must be the public domain when live)`);

const bot = await get(site + "/directory", "python-requests/2.31");
check(bot.res.status === 403, "a scraper User-Agent is turned away", `got ${bot.res.status}`);

if (api) {
  console.log(`\nAPI host: ${api}`);
  const health = await get(api + "/healthz", "uptime-check");
  check(health.res.status === 200 && health.body.trim() === "ok", "/healthz says ok", `${health.res.status} ${health.body.slice(0, 40)}`);
  const noKey = await get(api + "/api/v1/site");
  check(noKey.res.status === 403, "the API refuses calls without the frontend key", `got ${noKey.res.status}`);
  const forged = await get(api + "/api/v1/site", BROWSER, { "X-Frontend-Key": "guess", "X-Visitor-IP": "203.0.113.9" });
  check(forged.res.status === 403, "a wrong key is refused too", `got ${forged.res.status}`);
  if (apiOnly) {
    const oldPage = await get(api + "/directory");
    check(oldPage.res.status === 404, "the old Razor pages are not served on the API host", `got ${oldPage.res.status}`);
  }
}

if (rate) {
  console.log("\nRate limit (search is limited per visitor):");
  const codes = [];
  for (let i = 0; i < 30; i++) codes.push((await get(`${site}/search?q=test${i}`)).res.status);
  check(codes.includes(429), "fast repeated searches get 429", codes.join(" "));
  check(codes[0] === 200, "the first searches were answered", codes.slice(0, 3).join(" "));
}

console.log(failed ? `\n${failed} check(s) FAILED` : "\nAll checks passed");
process.exit(failed ? 1 : 0);
