// Browser-side client for the .NET JSON API. The pages are plain files on Cloudflare Pages; the visitor's browser
// calls the API itself (decision: browser-only frontend). Cookies (admin sign-in, vote cookie) travel with
// `credentials: "include"`; the API answers CORS for this site only.
import { data, redirect } from "react-router";

/** The API's address, set at build time (VITE_API_BASE_URL). Empty = same site (local dev with a proxy). */
export const API_BASE: string = ((import.meta.env.VITE_API_BASE_URL as string | undefined) ?? "").replace(/\/+$/, "");

/** Photos come from the API as `/uploads/...`; the page lives on another site, so they need the API's address in front. */
export function photoUrl(path: string | null | undefined): string {
  if (!path) return "";
  return /^(https?:|data:|blob:)/i.test(path) ? path : API_BASE + (path.startsWith("/") ? path : `/${path}`);
}

const JSON_HEADERS = { Accept: "application/json" };

async function send(method: "GET" | "POST", path: string, body?: unknown): Promise<Response> {
  const headers = new Headers(JSON_HEADERS);
  // A FormData body (forms with photos) is sent as multipart; fetch sets that Content-Type and its boundary itself.
  const isForm = body instanceof FormData;
  if (body !== undefined && !isForm) headers.set("Content-Type", "application/json");
  try {
    return await fetch(API_BASE + path, {
      method,
      headers,
      credentials: "include",
      body: body === undefined ? undefined : isForm ? body : JSON.stringify(body),
    });
  } catch {
    // Network failure or a blocked cross-site call: an error page, not a blank screen.
    throw new Error(`API not reachable for ${path}`);
  }
}

async function readJson<T>(res: Response): Promise<T | null> {
  const text = await res.text();
  return text ? (JSON.parse(text) as T) : null;
}

/** GET a JSON endpoint. 404 → this page's 404; 403/429 → their error pages; other failures → the error page. */
export async function apiGet<T>(_request: Request, path: string): Promise<T> {
  const res = await send("GET", path);
  if (res.status === 404) throw data("Not Found", { status: 404 });
  if (res.status === 403) throw data("Forbidden", { status: 403 });
  if (res.status === 429) throw data("Too Many Requests", { status: 429 });
  if (!res.ok) throw new Error(`API ${res.status} for ${path}`);
  return (await res.json()) as T;
}

/**
 * POST JSON or FormData for a form. Unlike apiGet it does not throw on 400: the API's refusal message
 * (`{ error }`) is for the visitor, so the form shows it. 404, 403 and 429 still become error pages.
 */
export async function apiPost<T = unknown>(
  _request: Request,
  path: string,
  body?: unknown,
): Promise<{ status: number; data: T | null }> {
  const res = await send("POST", path, body);
  if (res.status === 404) throw data("Not Found", { status: 404 });
  if (res.status === 403) throw data("Forbidden", { status: 403 });
  if (res.status === 429) throw data("Too Many Requests", { status: 429 });
  if (res.status >= 500) throw new Error(`API ${res.status} for ${path}`);
  return { status: res.status, data: await readJson<T>(res) };
}

export type AdminResult<T> = { status: number; data: T | null };

/**
 * Call an admin endpoint; the browser sends the admin cookie by itself.
 * - 401 (not signed in) sends the visitor to the login page, remembering where they wanted to go, unless `allowAnonymous`.
 * - 404 becomes the 404 page unless `allowMissing`; other failures behave like apiGet/apiPost.
 * `request` is the router's request: its URL is the page the visitor was heading to.
 */
export async function adminCall<T = unknown>(
  request: Request,
  method: "GET" | "POST",
  path: string,
  body?: unknown,
  opts: { allowAnonymous?: boolean; allowMissing?: boolean } = {},
): Promise<AdminResult<T>> {
  const res = await send(method, path, body);

  if (res.status === 401 && !opts.allowAnonymous) {
    const here = new URL(request.url);
    throw redirect(`/admin/login?returnUrl=${encodeURIComponent(here.pathname + here.search)}`);
  }
  if (res.status === 403) throw data("Forbidden", { status: 403 });
  if (res.status === 404 && !opts.allowMissing) throw data("Not Found", { status: 404 });
  if (res.status === 429) throw data("Too Many Requests", { status: 429 });
  if (res.status >= 500) throw new Error(`API ${res.status} for ${path}`);
  return { status: res.status, data: await readJson<T>(res) };
}
