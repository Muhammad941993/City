// SEO helpers, ported from the .NET Services/Seo.cs so the new pages keep the same signals.

// Query parameters that only track where a visitor came from; they never change the page.
const TRACKING_EXACT = ["fbclid", "gclid", "dclid", "msclkid", "yclid", "igshid", "mc_cid", "mc_eid", "_ga", "ref_src"];

function isTracking(key: string): boolean {
  const k = key.toLowerCase();
  return k.startsWith("utm_") || TRACKING_EXACT.includes(k);
}

/** The page's own address without tracking parameters (other parameters such as ?purpose=Rent are kept). */
export function canonicalUrl(baseUrl: string, url: URL): string {
  const kept = [...url.searchParams].filter(([k]) => !isTracking(k));
  const qs = kept.map(([k, v]) => `${encodeURIComponent(k)}=${encodeURIComponent(v)}`).join("&");
  return baseUrl + url.pathname + (qs ? `?${qs}` : "");
}

/** schema.org WebSite data for the home page. */
export function webSiteJsonLd(siteName: string, baseUrl: string) {
  return {
    "@context": "https://schema.org",
    "@type": "WebSite",
    name: siteName,
    url: baseUrl + "/",
    inLanguage: "ar",
  };
}
