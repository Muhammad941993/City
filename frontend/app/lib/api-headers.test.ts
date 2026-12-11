import { describe, expect, it } from "vitest";
import { apiHeaders, KEY_HEADER, readCookie, VISITOR_IP_HEADER } from "./api-headers";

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
