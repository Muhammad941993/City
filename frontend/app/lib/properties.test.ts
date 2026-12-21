import { describe, expect, it } from "vitest";
import { cleanPropertyQuery, hasAdvancedFilters, propertiesLink } from "./properties";

const q = (s: string) => new URLSearchParams(s);

describe("cleanPropertyQuery", () => {
  it("keeps valid filters and drops everything else", () => {
    const c = cleanPropertyQuery(q("purpose=Rent&type=Villa&area=3&minPrice=abc&maxPrice=500000&x=1&sort=PriceAsc"));
    expect(c.toString()).toBe("purpose=Rent&sort=PriceAsc&area=3&maxPrice=500000");
  });
});

describe("the kind filter (offers or wanted)", () => {
  it("accepts Offer and Wanted only", () => {
    expect(cleanPropertyQuery(q("kind=Wanted&purpose=Rent")).toString()).toBe("purpose=Rent&kind=Wanted");
    expect(cleanPropertyQuery(q("kind=Other")).toString()).toBe("");
  });
  it("counts as an active filter and survives changing the tab", () => {
    expect(hasAdvancedFilters(q("kind=Wanted"))).toBe(true);
    expect(propertiesLink(q("kind=Wanted"), { purpose: "Rent" })).toBe("/properties?kind=Wanted&purpose=Rent");
  });
});

describe("propertiesLink", () => {
  it("changes one filter, keeps the rest and resets the page", () => {
    expect(propertiesLink(q("purpose=Rent&area=2&p=4"), { type: "Shop" })).toBe("/properties?purpose=Rent&area=2&type=Shop");
  });
  it("removes a filter with null", () => {
    expect(propertiesLink(q("purpose=Rent&area=2"), { purpose: null })).toBe("/properties?area=2");
  });
  it("is plain /properties without filters", () => {
    expect(propertiesLink(q(""))).toBe("/properties");
  });
});

describe("hasAdvancedFilters", () => {
  it("ignores purpose and page", () => {
    expect(hasAdvancedFilters(q("purpose=Rent&p=2"))).toBe(false);
    expect(hasAdvancedFilters(q("type=Shop"))).toBe(true);
  });
});
