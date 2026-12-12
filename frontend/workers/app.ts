import { createRequestHandler } from "react-router";
import { apiHeaders } from "../app/lib/api-headers";
import { isPassthrough } from "../app/lib/passthrough";

const requestHandler = createRequestHandler(
  () => import("virtual:react-router/server-build"),
  import.meta.env.MODE,
);

export default {
  async fetch(request, env) {
    const url = new URL(request.url);

    // Photos, manifest, robots.txt and sitemap still come from the .NET app (see app/lib/passthrough.ts).
    if ((request.method === "GET" || request.method === "HEAD") && isPassthrough(url.pathname)) {
      const upstream = new URL(url.pathname + url.search, env.API_URL);
      const res = await fetch(upstream, { method: request.method, headers: apiHeaders(request, env.FRONTEND_KEY) });
      // Pass the answer on as it is (status, caching headers, body).
      return new Response(res.body, res);
    }

    return requestHandler(request);
  },
} satisfies ExportedHandler<Env>;
