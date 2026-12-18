import { describe, expect, it } from "vitest";
import { apiHeaders, cleanSecret, KEY_HEADER, readCookie, VISITOR_IP_HEADER, voteSetCookie } from "./api-headers";

const visitor = (headers: Record<string, string>) => new Request("https://city.example/", { headers });

describe("apiHeaders", () => {
  it("sends the key, the visitor's IP and their browser name", () => {
    const h = apiHeaders(visitor({ "CF-Connecting-IP": "198.51.100.7", "User-Agent": "Mozilla/5.0 Chrome/130" }), "k3y");
    expect(h.get(KEY_HEADER)).toBe("k3y");
    expect(h.get(VISITOR_IP_HEADER)).toBe("198.51.100.7");
    expect(h.get("User-Agent")).toBe("Mozilla/5.0 Chrome/130");
    expect(h.get("Accept")).toBe("application/json");
  });

  it("leaves out what it does not have (local development)", () => {
    const h = apiHeaders(visitor({}), "");
    expect(h.has(KEY_HEADER)).toBe(false);
    expect(h.has(VISITOR_IP_HEADER)).toBe(false);
  });

  it("never copies an IP header the visitor sent themselves", () => {
    const h = apiHeaders(visitor({ [VISITOR_IP_HEADER]: "10.0.0.1" }), "k3y");
    expect(h.has(VISITOR_IP_HEADER)).toBe(false);
  });

  it("forwards only the vote cookie", () => {
    const h = apiHeaders(visitor({ Cookie: "cg.admin=SECRET; cg.votes=3,7; other=x" }), "k3y");
    expect(h.get("Cookie")).toBe("cg.votes=3,7");
  });
});

describe("readCookie", () => {
  it("finds a cookie by exact name", () => {
    expect(readCookie("a=1; cg.votes=5", "cg.votes")).toBe("5");
    expect(readCookie("xcg.votes=5", "cg.votes")).toBeNull();
    expect(readCookie(null, "cg.votes")).toBeNull();
  });
});


describe("voteSetCookie", () => {
  it("is HttpOnly, lax, lasts a year and is Secure only over https", () => {
    const c = voteSetCookie("3,5", true);
    expect(c).toContain("cg.votes=3,5;");
    expect(c).toContain("HttpOnly");
    expect(c).toContain("SameSite=Lax");
    expect(c).toContain("Secure");
    expect(voteSetCookie("3", false)).not.toContain("Secure");
  });
  it("expires the cookie when no votes are left", () => {
    expect(voteSetCookie("", false)).toContain("1970");
  });
});

import { adminHeaders, isSameOrigin } from "./api-headers";

describe("adminHeaders", () => {
  it("passes on only the admin sign-in cookies, never the vote cookie or others", () => {
    const req = new Request("https://city.example/admin", {
      headers: { Cookie: "cg.admin=SESSION; other=1; cg.votes=3; Identity.TwoFactorUserId=U" },
    });
    const h = adminHeaders(req, "k3y");
    expect(h.get("Cookie")).toBe("cg.admin=SESSION; Identity.TwoFactorUserId=U");
    expect(h.get("X-Frontend-Key")).toBe("k3y");
  });
  it("sends no Cookie header without an admin session", () => {
    expect(adminHeaders(new Request("https://city.example/admin", { headers: { Cookie: "cg.votes=3" } }), "k").has("Cookie")).toBe(false);
  });
});

describe("isSameOrigin", () => {
  const post = (origin?: string) => new Request("https://city.example/admin", { method: "POST", headers: origin ? { Origin: origin } : {} });
  it("accepts the site's own origin and refuses others", () => {
    expect(isSameOrigin(post("https://city.example"))).toBe(true);
    expect(isSameOrigin(post("https://evil.example"))).toBe(false);
    expect(isSameOrigin(post("null"))).toBe(false);
  });
});

describe("cleanSecret", () => {
  it("drops a byte-order mark and spaces a Windows pipe can add", () => {
    expect(cleanSecret("\uFEFFabc123")).toBe("abc123");
    expect(cleanSecret("  abc123\r\n")).toBe("abc123");
    expect(cleanSecret(undefined)).toBe("");
  });

  it("sends a clean, ASCII-only key header", () => {
    const h = apiHeaders(new Request("https://x.test/"), "\uFEFFabc123");
    expect(h.get("X-Frontend-Key")).toBe("abc123");
  });
});
