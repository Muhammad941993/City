// Server-only: calls the .NET JSON API from inside the Worker. The ".server" name keeps this file
// (and the secret key it reads) out of the code sent to browsers.
import { env } from "cloudflare:workers";
import { data, redirect } from "react-router";
import { adminHeaders, apiHeaders, isSameOrigin } from "./api-headers";

/**
 * GET a JSON endpoint of the API, e.g. `apiGet<HomePage>(request, "/api/v1/home")`.
 * A 404 from the API becomes this page's 404; any other failure is an error page.
 */
/**
 * POST JSON to the API for a form. Unlike apiGet it does not throw on 400: the API's refusal message
 * (`{ error }`) is for the visitor, so the form shows it. 404 and 429 still become error pages.
 */
export async function apiPost<T = unknown>(
  request: Request,
  path: string,
  body?: unknown,
): Promise<{ status: number; data: T | null }> {
  const url = new URL(path, env.API_URL);
  const headers = apiHeaders(request, env.FRONTEND_KEY);
  // A FormData body (forms with photos) is sent as multipart; fetch sets that Content-Type and its boundary itself.
  const isForm = body instanceof FormData;
  if (body !== undefined && !isForm) headers.set("Content-Type", "application/json");
  const res = await fetch(url, {
    method: "POST",
    headers,
    body: body === undefined ? undefined : isForm ? body : JSON.stringify(body),
  });

  if (res.status === 404) throw data("Not Found", { status: 404 });
  if (res.status === 403) throw data("Forbidden", { status: 403 });
  if (res.status === 429) throw data("Too Many Requests", { status: 429 });
  if (res.status >= 500) throw new Error(`API ${res.status} for ${url.pathname}`);
  const text = await res.text();
  return { status: res.status, data: text ? (JSON.parse(text) as T) : null };
}

export async function apiGet<T>(request: Request, path: string): Promise<T> {
  const url = new URL(path, env.API_URL);
  const res = await fetch(url, { headers: apiHeaders(request, env.FRONTEND_KEY) });

  if (res.status === 404) throw data("Not Found", { status: 404 });
  // The API's bot filter turned the visitor away (empty or scraper User-Agent): answer them the same way.
  if (res.status === 403) throw data("Forbidden", { status: 403 });
  if (res.status === 429) throw data("Too Many Requests", { status: 429 });
  if (!res.ok) throw new Error(`API ${res.status} for ${url.pathname}`);
  return (await res.json()) as T;
}

/** What an admin call gives back: the answer, and the cookies the API set (login steps) to pass on to the browser. */
export type AdminResult<T> = { status: number; data: T | null; setCookies: string[] };

/**
 * Call an admin endpoint of the API with the visitor's admin sign-in cookies (decision 036).
 * - Refuses (403) a POST from another site.
 * - 401 (not signed in) sends the visitor to the login page, remembering where they wanted to go, unless `allowAnonymous`.
 * - 404 becomes the 404 page unless `allowMissing`; other failures behave like apiGet/apiPost.
 */
export async function adminCall<T = unknown>(
  request: Request,
  method: "GET" | "POST",
  path: string,
  body?: unknown,
  opts: { allowAnonymous?: boolean; allowMissing?: boolean } = {},
): Promise<AdminResult<T>> {
  if (method === "POST" && !isSameOrigin(request)) throw data("Forbidden", { status: 403 });
  const url = new URL(path, env.API_URL);
  const headers = adminHeaders(request, env.FRONTEND_KEY);
  const isForm = body instanceof FormData;
  if (body !== undefined && !isForm) headers.set("Content-Type", "application/json");
  const res = await fetch(url, {
    method,
    headers,
    body: body === undefined ? undefined : isForm ? body : JSON.stringify(body),
  });

  if (res.status === 401 && !opts.allowAnonymous) {
    const here = new URL(request.url);
    throw redirect(`/admin/login?returnUrl=${encodeURIComponent(here.pathname + here.search)}`);
  }
  if (res.status === 403) throw data("Forbidden", { status: 403 });
  if (res.status === 404 && !opts.allowMissing) throw data("Not Found", { status: 404 });
  if (res.status === 429) throw data("Too Many Requests", { status: 429 });
  if (res.status >= 500) throw new Error(`API ${res.status} for ${url.pathname}`);
  const text = await res.text();
  return { status: res.status, data: text ? (JSON.parse(text) as T) : null, setCookies: res.headers.getSetCookie() };
}

/** Headers for a redirect that must also pass on the cookies the API set. */
export function withCookies(setCookies: string[]): Headers {
  const h = new Headers();
  for (const c of setCookies) h.append("Set-Cookie", c);
  return h;
}
