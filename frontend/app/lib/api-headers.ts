// Builds the headers for a call from this Worker to the .NET API (decision 027).
// Kept free of Cloudflare imports so it can be unit-tested with Vitest.

export const KEY_HEADER = "X-Frontend-Key";
export const VISITOR_IP_HEADER = "X-Visitor-IP";

/** The only cookie the API reads (which suggestions this visitor voted for). Other cookies never leave the Worker. */
export const VOTE_COOKIE = "cg.votes";

/**
 * Headers for an API call made on behalf of the visitor's `request`.
 * - the shared key proves the call comes from our frontend (left out when empty, for local development);
 * - the visitor's IP (Cloudflare puts it in CF-Connecting-IP) keeps the per-visitor rate limits working;
 * - the visitor's User-Agent lets the API's bot filter judge the visitor, not the Worker.
 */
export function apiHeaders(request: Request, key: string | undefined): Headers {
  const h = new Headers({ Accept: "application/json" });
  if (key) h.set(KEY_HEADER, key);

  const ip = request.headers.get("CF-Connecting-IP");
  if (ip) h.set(VISITOR_IP_HEADER, ip);

  const ua = request.headers.get("User-Agent");
  if (ua) h.set("User-Agent", ua);

  const vote = readCookie(request.headers.get("Cookie"), VOTE_COOKIE);
  if (vote !== null) h.set("Cookie", `${VOTE_COOKIE}=${vote}`);

  return h;
}

/** The raw value of one cookie from a Cookie header, or null. */
export function readCookie(header: string | null, name: string): string | null {
  if (!header) return null;
  for (const part of header.split(";")) {
    const eq = part.indexOf("=");
    if (eq > 0 && part.slice(0, eq).trim() === name) return part.slice(eq + 1).trim();
  }
  return null;
}
