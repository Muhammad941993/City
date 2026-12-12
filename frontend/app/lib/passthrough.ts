// Addresses the .NET app still serves itself. The Worker forwards them unchanged, so visitors and search engines
// keep using one domain: uploaded photos, the home-screen manifest, robots.txt and the sitemap.

const EXACT = new Set(["/site.webmanifest", "/robots.txt", "/sitemap.xml"]);

export function isPassthrough(pathname: string): boolean {
  return EXACT.has(pathname) || pathname.startsWith("/uploads/");
}
