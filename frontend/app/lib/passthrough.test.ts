import { describe, expect, it } from "vitest";
import { isPassthrough } from "./passthrough";

describe("isPassthrough", () => {
  it("forwards photos and the files the .NET app generates", () => {
    for (const p of ["/uploads/abc.webp", "/uploads/abc_t.webp", "/site.webmanifest", "/robots.txt", "/sitemap.xml"])
      expect(isPassthrough(p)).toBe(true);
  });

  it("leaves pages and look-alikes to React Router", () => {
    for (const p of ["/", "/directory", "/places/1", "/uploads", "/robots.txt.bak", "/api/v1/site"])
      expect(isPassthrough(p)).toBe(false);
  });
});
