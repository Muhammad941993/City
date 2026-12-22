import { useEffect } from "react";
import {
  isRouteErrorResponse,
  Link,
  Links,
  Meta,
  Outlet,
  Scripts,
  ScrollRestoration,
  useMatches,
  useRouteLoaderData,
} from "react-router";

import type { Route } from "./+types/root";
import { InstallHelpDialog } from "./components/Install";
import { LoadingBar } from "./components/LoadingBar";
import { BottomNav, SiteFooter, SiteHeader } from "./components/SiteChrome";
import { apiGet } from "./lib/api";
import { createSiteCache, needsFreshSiteInfo } from "./lib/site-cache";
import type { SiteInfo } from "./lib/types";
import font400 from "@fontsource/ibm-plex-sans-arabic/files/ibm-plex-sans-arabic-arabic-400-normal.woff2?url";
import font700 from "@fontsource/ibm-plex-sans-arabic/files/ibm-plex-sans-arabic-arabic-700-normal.woff2?url";
import siteCss from "./styles/site.css?url";

/** Each route may export `handle = { nav: "home" }` to mark its menu item as the current page. */
export type RouteHandle = { nav?: string; bodyClass?: string };

/** One copy per browser tab, reused for a minute (decision 039): the root loader reruns after every form and search change. */
const siteCache = createSiteCache<SiteInfo>();

/** Site name, contact and feature switches for every page; `baseUrl` is the public address used in SEO tags. */
export async function clientLoader({ request }: Route.ClientLoaderArgs) {
  const fresh = needsFreshSiteInfo(new URL(request.url).pathname);
  const site = await siteCache.get(() => apiGet<SiteInfo>(request, "/api/v1/site"), fresh);
  const baseUrl = site.baseUrl ?? new URL(request.url).origin;
  return { site, baseUrl };
}

/** Title of the static shell (before the first page loads). Every page sets its own, which replaces this one. */
export function meta() {
  return [{ title: "دليل المدينة" }];
}

export const links: Route.LinksFunction = () => [
  { rel: "icon", href: "/favicon.svg", type: "image/svg+xml" },
  { rel: "icon", href: "/favicon.ico", sizes: "any" },
  { rel: "apple-touch-icon", href: "/apple-touch-icon.png" },
  { rel: "manifest", href: "/site.webmanifest" },
  // Every page uses these two weights at once, so fetch them together with the styles instead of after them.
  { rel: "preload", href: font400, as: "font", type: "font/woff2", crossOrigin: "anonymous" },
  { rel: "preload", href: font700, as: "font", type: "font/woff2", crossOrigin: "anonymous" },
  { rel: "stylesheet", href: siteCss },
];

export function Layout({ children }: { children: React.ReactNode }) {
  // The root loader's data is missing when it failed (for example the API is down); the error page then
  // shows a plain header without the menu.
  const data = useRouteLoaderData<typeof clientLoader>("root");
  const handles = useMatches().map((m) => m.handle as RouteHandle | undefined);
  const bodyClass = handles.map((h) => h?.bodyClass).filter(Boolean).at(-1);
  const nav = handles
    .map((h) => h?.nav)
    .filter(Boolean)
    .at(-1);

  useCloseMoreMenus();

  return (
    <html lang="ar" dir="rtl">
      <head>
        <meta charSet="utf-8" />
        <meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover" />
        <meta name="theme-color" content="#0B7A83" />
        <Meta />
        <Links />
      </head>
      <body className={bodyClass}>
        <LoadingBar />
        {data && <SiteHeader site={data.site} nav={nav} />}
        <main className="wrap">{children}</main>
        {data && <SiteFooter site={data.site} />}
        {data && <BottomNav site={data.site} nav={nav} />}
        <InstallHelpDialog />
        <ScrollRestoration />
        <Scripts />
      </body>
    </html>
  );
}

/** Shown while the first site info loads (static files carry no data): the page frame without the menu. */
export function HydrateFallback() {
  return (
    <div className="page" aria-busy="true">
      <p className="muted" style={{ textAlign: "center", padding: "48px 0" }} role="status">
        جاري التحميل…
      </p>
    </div>
  );
}

export default function App() {
  return <Outlet />;
}

/** "More" menus (<details class="more">) close when tapping elsewhere, choosing an item or pressing Escape (was in site.js). */
function useCloseMoreMenus() {
  useEffect(() => {
    const closeAll = (except?: EventTarget | null) =>
      document.querySelectorAll("details.more[open]").forEach((d) => {
        if (!(except instanceof Node && d.contains(except))) d.removeAttribute("open");
      });
    const onClick = (e: MouseEvent) =>
      closeAll(e.target instanceof Element && e.target.closest(".more-menu a, .more-menu button") ? null : e.target);
    const onKey = (e: KeyboardEvent) => e.key === "Escape" && closeAll();
    document.addEventListener("click", onClick);
    document.addEventListener("keydown", onKey);
    return () => {
      document.removeEventListener("click", onClick);
      document.removeEventListener("keydown", onKey);
    };
  }, []);
}

export function ErrorBoundary({ error }: Route.ErrorBoundaryProps) {
  let title = "حصلت مشكلة";
  let details = "جرّب تاني بعد شوية.";
  let stack: string | undefined;

  if (isRouteErrorResponse(error) && error.status === 404) {
    title = "الصفحة دي مش موجودة";
    details = "ممكن تكون اتشالت أو الرابط فيه غلطة.";
  } else if (isRouteErrorResponse(error) && error.status === 429) {
    title = "طلبات كتير في وقت قصير";
    details = "استنى شوية وجرّب تاني.";
  } else if (import.meta.env.DEV && error instanceof Error) {
    details = error.message;
    stack = error.stack;
  }

  return (
    <div className="page">
      <section className="card pad stack" style={{ textAlign: "center" }}>
        <title>{title}</title>
        <h1>{title}</h1>
        <p>{details}</p>
        <p>
          <Link to="/">الرئيسية</Link>
        </p>
        {stack && (
          <pre style={{ textAlign: "left", direction: "ltr", overflowX: "auto" }}>
            <code>{stack}</code>
          </pre>
        )}
      </section>
    </div>
  );
}
