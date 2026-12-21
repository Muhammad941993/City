// Runs after `react-router build` (npm run build): writes the files only the final build can know.
//   build/client/_headers   security headers for Cloudflare Pages; the CSP lists the hash of every inline script
//                           of index.html (React Router writes a few), so no 'unsafe-inline' is needed.
//   build/client/robots.txt  points search engines to the sitemap the API generates.
// The API's address comes from VITE_API_BASE_URL (same variable the app was built with).
import { createHash } from "node:crypto";
import { readFileSync, writeFileSync, existsSync } from "node:fs";

const OUT = "build/client";
import { loadEnv } from "vite";
const mode = process.argv.includes("--mode") ? process.argv[process.argv.indexOf("--mode") + 1] : "production";
const api = (process.env.VITE_API_BASE_URL ?? loadEnv(mode, process.cwd(), "VITE_").VITE_API_BASE_URL ?? "").replace(/\/+$/, "");
const apiOrigin = api ? new URL(api).origin : "";
// Photos kept in Cloudflare R2 load from the bucket's public address (PHOTOS_URL, set by deploy-frontend.ps1).
const photosOrigin = process.env.PHOTOS_URL ? new URL(process.env.PHOTOS_URL).origin : "";

const indexPath = `${OUT}/index.html`;
if (!existsSync(indexPath)) {
  console.error(`${indexPath} not found: run "react-router build" first (ssr must be false).`);
  process.exit(1);
}
const html = readFileSync(indexPath, "utf8");

// Inline scripts that run (JSON-LD data blocks are never executed, so the CSP does not apply to them).
const hashes = [...html.matchAll(/<script(?![^>]*\bsrc=)([^>]*)>([\s\S]*?)<\/script>/g)]
  .filter((m) => !/application\/ld\+json/.test(m[1]))
  .map((m) => `'sha256-${createHash("sha256").update(m[2]).digest("base64")}'`);

const csp = [
  "default-src 'self'",
  `script-src 'self' ${hashes.join(" ")} https://challenges.cloudflare.com`.replace(/ +/g, " "),
  "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com",
  "font-src 'self' https://fonts.gstatic.com",
  // Photos come from the API (disk) or the R2 bucket; blob: images are the previews of picked files in the add forms.
  `img-src 'self' data: blob:${apiOrigin ? ` ${apiOrigin}` : ""}${photosOrigin ? ` ${photosOrigin}` : ""}`,
  `connect-src 'self'${apiOrigin ? ` ${apiOrigin}` : ""} https://challenges.cloudflare.com`,
  "frame-src https://challenges.cloudflare.com",
  "object-src 'none'",
  "base-uri 'self'",
  "form-action 'self'",
  "frame-ancestors 'none'",
].join("; ");

const common = [
  "  X-Content-Type-Options: nosniff",
  "  Referrer-Policy: strict-origin-when-cross-origin",
  "  Permissions-Policy: camera=(), microphone=(), geolocation=(), payment=(), usb=()",
  "  X-Frame-Options: DENY",
];
const headers = [
  "/*",
  ...common,
  `  Content-Security-Policy: ${csp}`,
  "",
  // The admin area is private: never cached, never indexed.
  "/admin",
  "  Cache-Control: no-store",
  "  X-Robots-Tag: noindex, nofollow",
  "/admin/*",
  "  Cache-Control: no-store",
  "  X-Robots-Tag: noindex, nofollow",
  "",
].join("\n");
writeFileSync(`${OUT}/_headers`, headers);

const robots = ["User-agent: *", "Disallow: /admin", "Disallow: /search", "Disallow: /suggestions", ""];
if (api) robots.push(`Sitemap: ${api}/sitemap.xml`, "");
writeFileSync(`${OUT}/robots.txt`, robots.join("\n"));

console.log(`build-static: ${hashes.length} inline script hash(es), API ${apiOrigin || "(same site)"}`);
