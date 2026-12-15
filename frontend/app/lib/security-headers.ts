// Browser security headers for every page the Worker renders (decision 040). The same rules as the Razor site's
// SecurityHeadersMiddleware, except scripts: React Router writes inline scripts that differ on every page, so instead
// of one fixed hash each response gets a fresh random "nonce" that only its own scripts carry.
// Kept free of Cloudflare and React imports so it can be unit-tested with Vitest.

/** A fresh random nonce (128 bits, base64) for one response. */
export function createNonce(): string {
  const bytes = crypto.getRandomValues(new Uint8Array(16));
  return btoa(String.fromCharCode(...bytes));
}

/**
 * The Content-Security-Policy for one page.
 * Turnstile (spam check) needs script, frame and connect access to challenges.cloudflare.com; fonts come from
 * Google Fonts; `blob:` images are the photo previews in the add-place/property forms (picked files, never uploaded).
 */
export function contentSecurityPolicy(nonce: string): string {
  return [
    "default-src 'self'",
    `script-src 'self' 'nonce-${nonce}' https://challenges.cloudflare.com`,
    "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com",
    "font-src 'self' https://fonts.gstatic.com",
    "img-src 'self' data: blob:",
    "connect-src 'self' https://challenges.cloudflare.com",
    "frame-src https://challenges.cloudflare.com",
    "object-src 'none'",
    "base-uri 'self'",
    "form-action 'self'",
    "frame-ancestors 'none'",
  ].join("; ");
}

/**
 * Adds the security headers to a page response. `withCsp` is false in development, where Vite's hot reload injects
 * scripts of its own that carry no nonce.
 */
export function applySecurityHeaders(headers: Headers, pathname: string, nonce: string, withCsp: boolean): void {
  if (withCsp) headers.set("Content-Security-Policy", contentSecurityPolicy(nonce));
  headers.set("X-Content-Type-Options", "nosniff");
  headers.set("Referrer-Policy", "strict-origin-when-cross-origin");
  headers.set("Permissions-Policy", "camera=(), microphone=(), geolocation=(), payment=(), usb=()");
  headers.set("X-Frame-Options", "DENY");

  // Admin pages are private: never cached, never indexed.
  if (pathname === "/admin" || pathname.startsWith("/admin/")) {
    headers.set("Cache-Control", "no-store");
    headers.set("X-Robots-Tag", "noindex, nofollow");
  }
}
