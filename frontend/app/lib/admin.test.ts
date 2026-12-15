import { describe, expect, it } from "vitest";
import { safeReturn } from "./admin";

describe("safeReturn", () => {
  it("keeps addresses inside the admin area", () => {
    expect(safeReturn("/admin")).toBe("/admin");
    expect(safeReturn("/admin/places?x=1")).toBe("/admin/places?x=1");
  });
  it("falls back to /admin for anything else", () => {
    for (const bad of [null, "", "https://evil.example", "//evil.example", "/administrator", "/other", "javascript:1"])
      expect(safeReturn(bad), String(bad)).toBe("/admin");
  });
});
