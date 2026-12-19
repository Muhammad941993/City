// The <head> tags every page gets (port of the head part of _Layout.cshtml): title, description,
// canonical or noindex, Open Graph and optional JSON-LD.
import type { SiteInfo } from "./types";
import { canonicalUrl } from "./seo";

type Options = {
  site: SiteInfo;
  baseUrl: string;
  /** The page's address (React Router's `location`). */
  location: { pathname: string; search: string };
  /** Page title; the site name is added after it. Empty = just the site name. */
  title?: string;
  description?: string;
  /** Own canonical path + query (e.g. "/directory/health?sub=3"); default = this address minus tracking parameters. */
  canonicalPath?: string;
  /** Keep the page out of search results (and give it no canonical: the two signals would contradict). */
  noIndex?: boolean;
  /** Share image path; default is the site's 1200x630 picture. */
  ogImage?: string;
  /** schema.org data as an object, or as an already-serialised JSON string (from the API). */
  jsonLd?: object | string;
};

export function pageMeta(o: Options) {
  const { site, baseUrl } = o;
  const fullTitle = o.title ? `${o.title} | ${site.siteName}` : site.siteName;
  const description =
    o.description ??
    (site.features.properties
      ? `${site.siteName}: أرقام المحلات والخدمات والطوارئ، وعقارات للبيع والإيجار من المالك مباشرة.`
      : `${site.siteName}: أرقام المحلات والخدمات والطوارئ في مكان واحد.`);
  const url = o.canonicalPath
    ? baseUrl + o.canonicalPath
    : canonicalUrl(baseUrl, new URL(o.location.pathname + o.location.search, baseUrl));
  const ogImage = o.ogImage ?? "/img/share.png";

  const tags: Record<string, unknown>[] = [
    { title: fullTitle },
    { name: "description", content: description },
    o.noIndex ? { name: "robots", content: "noindex" } : { tagName: "link", rel: "canonical", href: url },
    { property: "og:site_name", content: site.siteName },
    { property: "og:title", content: o.title ?? site.siteName },
    { property: "og:description", content: description },
    { property: "og:url", content: url },
    { property: "og:type", content: "website" },
    { property: "og:locale", content: "ar_EG" },
    { property: "og:image", content: /^https?:/.test(ogImage) ? ogImage : baseUrl + ogImage },
    { name: "twitter:card", content: "summary_large_image" },
  ];
  if (ogImage === "/img/share.png")
    tags.push({ property: "og:image:width", content: "1200" }, { property: "og:image:height", content: "630" });
  if (o.jsonLd) tags.push({ "script:ld+json": typeof o.jsonLd === "string" ? JSON.parse(o.jsonLd) : o.jsonLd });
  return tags;
}
