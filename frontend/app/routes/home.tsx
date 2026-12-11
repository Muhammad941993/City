import { Form, Link } from "react-router";
import type { Route } from "./+types/home";
import type { RouteHandle } from "~/root";
import { Emergency } from "~/components/Emergency";
import { Icon } from "~/components/Icon";
import { PropertyCard } from "~/components/PropertyCard";
import { apiGet } from "~/lib/api.server";
import { canonicalUrl, webSiteJsonLd } from "~/lib/seo";
import type { HomePage } from "~/lib/types";

export const handle: RouteHandle = { nav: "home" };

export async function loader({ request }: Route.LoaderArgs) {
  return apiGet<HomePage>(request, "/api/v1/home");
}

export function meta({ matches, location }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  const { site, baseUrl } = root;
  const description = site.features.properties
    ? `${site.siteName}: أرقام المحلات والخدمات والطوارئ، وعقارات للبيع والإيجار من المالك مباشرة.`
    : `${site.siteName}: أرقام المحلات والخدمات والطوارئ في مكان واحد.`;
  const url = canonicalUrl(baseUrl, new URL(location.pathname + location.search, baseUrl));
  return [
    { title: site.siteName },
    { name: "description", content: description },
    { tagName: "link", rel: "canonical", href: url },
    { property: "og:site_name", content: site.siteName },
    { property: "og:title", content: site.siteName },
    { property: "og:description", content: description },
    { property: "og:url", content: url },
    { property: "og:type", content: "website" },
    { property: "og:locale", content: "ar_EG" },
    { property: "og:image", content: `${baseUrl}/img/share.png` },
    { property: "og:image:width", content: "1200" },
    { property: "og:image:height", content: "630" },
    { name: "twitter:card", content: "summary_large_image" },
    { "script:ld+json": webSiteJsonLd(site.siteName, baseUrl) },
  ];
}

export default function Home({ loaderData, matches }: Route.ComponentProps) {
  const { categories, emergency, latestProperties } = loaderData;
  const site = matches[0].loaderData.site;
  const propertiesOn = site.features.properties;

  return (
    <div className="page">
      <h1 className="sr-only">{site.siteName}</h1>

      <Form action="/search" method="get" role="search">
        <label className="search-box search-lg">
          <Icon name="search" size={22} stroke={2.2} />
          <span className="sr-only">بحث</span>
          <input
            type="search"
            name="q"
            placeholder={propertiesOn ? "دوّر على رقم، محل، أو عقار…" : "دوّر على رقم أو محل…"}
            autoComplete="off"
          />
          <button className="btn btn-primary btn-sm" type="submit">
            بحث
          </button>
        </label>
      </Form>

      <section className="card pad stack" aria-labelledby="cats-title">
        <div className="section-title" style={{ padding: 0 }}>
          <h2 id="cats-title">أرقام وخدمات</h2>
          <Link to="/directory" className="small">
            كل التصنيفات
          </Link>
        </div>
        <div className="cat-grid">
          {categories.map((c) => (
            <Link key={c.id} className="cat-tile" to={`/directory/${c.slug}`}>
              <span className="cat-icon" style={{ background: c.tone.bg, color: c.tone.fg }}>
                <Icon name={c.icon} size={28} />
              </span>
              {c.name}
            </Link>
          ))}
        </div>
      </section>

      <div className="actions">
        {propertiesOn && (
          <Link className="btn btn-primary" to="/properties/add">
            <Icon name="building" size={20} /> أضف عقارك
          </Link>
        )}
        <Link className="btn" to="/places/add">
          <Icon name="store" size={20} /> أضف محلك
        </Link>
      </div>

      {propertiesOn && (
        <section className="stack" aria-labelledby="latest-title">
          <div className="section-title">
            <h2 id="latest-title">أحدث العقارات</h2>
            <Link to="/properties" className="small">
              شوف الكل
            </Link>
          </div>
          {latestProperties.length === 0 ? (
            <div className="card empty">
              لسه مفيش عقارات منشورة. <Link to="/properties/add">أضف أول إعلان</Link>
            </div>
          ) : (
            <div className="prop-scroll">
              {latestProperties.map((p) => (
                <PropertyCard key={p.id} property={p} />
              ))}
            </div>
          )}
        </section>
      )}

      <Emergency places={emergency} />
    </div>
  );
}
