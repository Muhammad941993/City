import { describe, expect, it } from "vitest";
import { applySecurityHeaders, contentSecurityPolicy, createNonce } from "./security-headers";

describe("createNonce", () => {
  it("is random and long enough", () => {
    const a = createNonce();
    const b = createNonce();
    expect(a).not.toBe(b);
    expect(atob(a)).toHaveLength(16);
  });
});

describe("contentSecurityPolicy", () => {
  it("allows only this page's scripts, never framing, and the Turnstile check", () => {
    const csp = contentSecurityPolicy("abc123");
    expect(csp).toContain("script-src 'self' 'nonce-abc123' https://challenges.cloudflare.com");
    expect(csp).toContain("frame-ancestors 'none'");
    expect(csp).toContain("frame-src https://challenges.cloudflare.com");
    expect(csp).toContain("img-src 'self' data: blob:");
    expect(csp).not.toContain("unsafe-eval");
    expect(csp).not.toMatch(/script-src[^;]*unsafe-inline/);
  });
});

describe("applySecurityHeaders", () => {
  it("sets the browser protections on public pages", () => {
    const h = new Headers();
    applySecurityHeaders(h, "/directory", "n1", true);
    expect(h.get("Content-Security-Policy")).toContain("'nonce-n1'");
    expect(h.get("X-Frame-Options")).toBe("DENY");
    expect(h.get("X-Content-Type-Options")).toBe("nosniff");
    expect(h.get("Cache-Control")).toBeNull();
    expect(h.get("X-Robots-Tag")).toBeNull();
  });

  it("keeps admin pages out of caches and search engines", () => {
    for (const p of ["/admin", "/admin/places"]) {
      const h = new Headers();
      applySecurityHeaders(h, p, "n1", true);
      expect(h.get("Cache-Control")).toBe("no-store");
      expect(h.get("X-Robots-Tag")).toBe("noindex, nofollow");
    }
  });

  it("leaves the CSP out in development only", () => {
    const h = new Headers();
    applySecurityHeaders(h, "/", "n1", false);
    expect(h.get("Content-Security-Policy")).toBeNull();
    expect(h.get("X-Frame-Options")).toBe("DENY");
  });
});
