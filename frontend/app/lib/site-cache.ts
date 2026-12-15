// Short memory cache for the site info (name, contact, feature switches) that every page loads (decision 039).
// Without it each page view costs two API calls (site + the page itself), so visitors who share one mobile IP
// would reach the API's per-IP limit twice as fast. The info is the same for every visitor, so one copy per
// Worker instance is enough. Kept free of Cloudflare imports so it can be unit-tested with Vitest.

/** How long one copy is used. A change in /admin/settings shows on public pages after at most this long. */
export const SITE_CACHE_MS = 60_000;

type Entry<T> = { value: T; expires: number };

export function createSiteCache<T>(ttlMs = SITE_CACHE_MS, now: () => number = Date.now) {
  let entry: Entry<T> | null = null;
  let pending: Promise<T> | null = null;

  return {
    /**
     * The cached value, or `load()`'s fresh one. `fresh` skips the cache (admin pages, so the admin sees a change at
     * once) and refreshes it. Failures are never cached: the next call simply tries again. Calls that arrive while
     * a load is running share it, so a burst of visitors after expiry makes one API call, not many.
     */
    async get(load: () => Promise<T>, fresh = false): Promise<T> {
      if (!fresh && entry && entry.expires > now()) return entry.value;
      if (!fresh && pending) return pending;

      const p = load().then((value) => {
        entry = { value, expires: now() + ttlMs };
        return value;
      });
      const shared = p.finally(() => {
        if (pending === shared) pending = null;
      });
      if (!fresh) pending = shared;
      return shared;
    },

    clear() {
      entry = null;
      pending = null;
    },
  };
}

/** Admin pages always read the site info fresh. */
export function needsFreshSiteInfo(pathname: string): boolean {
  return pathname === "/admin" || pathname.startsWith("/admin/");
}
