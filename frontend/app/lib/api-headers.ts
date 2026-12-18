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
  const cleanKey = cleanSecret(key);
  if (cleanKey) h.set(KEY_HEADER, cleanKey);

  const ip = request.headers.get("CF-Connecting-IP");
  if (ip) h.set(VISITOR_IP_HEADER, ip);

  const ua = request.headers.get("User-Agent");
  if (ua) h.set("User-Agent", ua);

  const vote = readCookie(request.headers.get("Cookie"), VOTE_COOKIE);
  if (vote !== null) h.set("Cookie", `${VOTE_COOKIE}=${vote}`);

  return h;
}

/** The cookies of the admin sign-in: the session itself and the two small ones of the 2-step login. Nothing else is passed on. */
export const ADMIN_COOKIES = ["cg.admin", "Identity.TwoFactorUserId", "Identity.TwoFactorRememberMe"];

/**
 * Headers for an admin API call: like apiHeaders, but carrying the admin sign-in cookies instead of the vote cookie.
 * Used only by the admin pages; public pages never send these cookies anywhere.
 */
export function adminHeaders(request: Request, key: string | undefined): Headers {
  const h = apiHeaders(request, key);
  h.delete("Cookie");
  const cookie = request.headers.get("Cookie");
  const parts = ADMIN_COOKIES.flatMap((name) => {
    const v = readCookie(cookie, name);
    return v === null ? [] : [`${name}=${v}`];
  });
  if (parts.length) h.set("Cookie", parts.join("; "));
  return h;
}

/** Same-origin check for admin forms: a POST that names another site as its origin is refused. */
export function isSameOrigin(request: Request): boolean {
  const origin = request.headers.get("Origin");
  if (!origin || origin === "null") return origin === null; // browsers always send Origin on POST; "null" is not trusted
  try {
    return new URL(origin).host === new URL(request.url).host;
  } catch {
    return false;
  }
}

/**
 * The Set-Cookie line that stores the vote cookie value the API returned. HttpOnly (scripts never read it),
 * kept for a year, sent only over https when the site itself is https (same attributes as the Razor page used).
 */
export function voteSetCookie(value: string, secure: boolean): string {
  const expires = value === "" ? "Thu, 01 Jan 1970 00:00:00 GMT" : new Date(Date.now() + 365 * 24 * 3600 * 1000).toUTCString();
  return `${VOTE_COOKIE}=${value}; Path=/; Expires=${expires}; HttpOnly; SameSite=Lax${secure ? "; Secure" : ""}`;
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

/**
 * The key as stored, without an invisible byte-order mark or spaces around it. A Windows pipe once stored the
 * secret with a leading BOM, which made the header invalid and every API call fail with 502.
 */
export function cleanSecret(key: string | undefined): string {
  return (key ?? "").replace(/^\uFEFF/, "").trim();
}
