import { describe, expect, it } from "vitest";
import { createSiteCache, needsFreshSiteInfo } from "./site-cache";

function clock(start = 0) {
  let t = start;
  return { now: () => t, advance: (ms: number) => (t += ms) };
}

describe("createSiteCache", () => {
  it("calls the API once per minute, not once per page", async () => {
    const c = clock();
    const cache = createSiteCache<string>(60_000, c.now);
    let calls = 0;
    const load = async () => `v${++calls}`;

    expect(await cache.get(load)).toBe("v1");
    expect(await cache.get(load)).toBe("v1");
    c.advance(59_999);
    expect(await cache.get(load)).toBe("v1");
    c.advance(2);
    expect(await cache.get(load)).toBe("v2");
    expect(calls).toBe(2);
  });

  it("shares one call between visitors arriving at the same moment", async () => {
    const cache = createSiteCache<string>(60_000, clock().now);
    let calls = 0;
    const load = () => new Promise<string>((r) => setTimeout(() => r(`v${++calls}`), 5));
    const all = await Promise.all([cache.get(load), cache.get(load), cache.get(load)]);
    expect(all).toEqual(["v1", "v1", "v1"]);
    expect(calls).toBe(1);
  });

  it("never keeps a failure: the next page tries the API again", async () => {
    const cache = createSiteCache<string>(60_000, clock().now);
    await expect(cache.get(() => Promise.reject(new Error("API down")))).rejects.toThrow("API down");
    expect(await cache.get(async () => "ok")).toBe("ok");
  });

  it("fresh reads skip the cache and update it", async () => {
    const cache = createSiteCache<string>(60_000, clock().now);
    expect(await cache.get(async () => "old")).toBe("old");
    expect(await cache.get(async () => "new", true)).toBe("new");
    expect(await cache.get(async () => "unused")).toBe("new");
  });
});

describe("needsFreshSiteInfo", () => {
  it("is true for admin pages only", () => {
    expect(needsFreshSiteInfo("/admin")).toBe(true);
    expect(needsFreshSiteInfo("/admin/settings")).toBe(true);
    expect(needsFreshSiteInfo("/")).toBe(false);
    expect(needsFreshSiteInfo("/administration")).toBe(false);
    expect(needsFreshSiteInfo("/directory")).toBe(false);
  });
});
