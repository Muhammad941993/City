import { describe, expect, it } from "vitest";
import { bottomNav, isTiered, navItems } from "./nav";
import { canonicalUrl } from "./seo";

const flags = (properties: boolean, suggestions: boolean) => ({ properties, suggestions, images: false });

describe("navItems", () => {
  it("shows a feature's menu item only when it is switched on", () => {
    expect(navItems(flags(false, true)).map((i) => i.key)).toEqual(["home", "directory", "suggestions"]);
    expect(navItems(flags(true, true)).map((i) => i.key)).toEqual(["home", "directory", "properties", "suggestions"]);
  });

  it("uses the More menu only when more than 3 items", () => {
    expect(isTiered(navItems(flags(false, true)))).toBe(false);
    expect(isTiered(navItems(flags(true, true)))).toBe(true);
  });

  it("keeps up to 4 bottom tabs and moves the rest into More", () => {
    const four = navItems(flags(true, true));
    expect(bottomNav(four).more).toEqual([]);
    const five = [...four, { key: "x", href: "/x", top: "x", bottom: "x", icon: "store" }];
    const { visible, more } = bottomNav(five);
    expect(visible.map((i) => i.key)).toEqual(["home", "directory", "properties"]);
    expect(more.map((i) => i.key)).toEqual(["suggestions", "x"]);
  });

  it("makes room for the More menu when it holds the install button", () => {
    const { visible, more } = bottomNav(navItems(flags(true, true)), true);
    expect(visible.map((i) => i.key)).toEqual(["home", "directory", "properties"]);
    expect(more.map((i) => i.key)).toEqual(["suggestions"]);
    expect(bottomNav(navItems(flags(true, false)), true)).toEqual({ visible: navItems(flags(true, false)), more: [] });
  });
});

describe("canonicalUrl", () => {
  it("drops tracking parameters and keeps real ones", () => {
    const url = new URL("https://x.test/properties?purpose=Rent&utm_source=fb&fbclid=1");
    expect(canonicalUrl("https://city.example", url)).toBe("https://city.example/properties?purpose=Rent");
  });
});
