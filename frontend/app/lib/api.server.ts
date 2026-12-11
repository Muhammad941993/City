// Server-only: calls the .NET JSON API from inside the Worker. The ".server" name keeps this file
// (and the secret key it reads) out of the code sent to browsers.
import { env } from "cloudflare:workers";
import { data } from "react-router";
import { apiHeaders } from "./api-headers";

/**
 * GET a JSON endpoint of the API, e.g. `apiGet<HomePage>(request, "/api/v1/home")`.
 * A 404 from the API becomes this page's 404; any other failure is an error page.
 */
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
