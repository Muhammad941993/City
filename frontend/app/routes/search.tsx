// /search — one box across the directory and the properties, narrowed by category (?cat=) and paged (?p=).
// Port of Pages/Search.cshtml. Always noindex (search results are thin pages).
import { Form, Link } from "react-router";
import type { Route } from "./+types/search";
import { Chips } from "~/components/Chips";
import { Icon } from "~/components/Icon";
import { Pager } from "~/components/Pager";
import { PlaceCard } from "~/components/PlaceCard";
import { PropertyCard } from "~/components/PropertyCard";
import { apiGet } from "~/lib/api.server";
import { pageMeta } from "~/lib/meta";
import type { SearchPageResult } from "~/lib/types";

/** Value of ?cat= that means "properties only" (same as the API). */
const PROPERTIES_SCOPE = "_properties";

export async function loader({ request }: Route.LoaderArgs) {
  const q = new URL(request.url).searchParams;
  const api = new URLSearchParams();
  const text = q.get("q")?.trim().slice(0, 100);
  if (text) api.set("q", text);
  const cat = q.get("cat");
  if (cat && /^[\w-]{1,60}$/.test(cat)) api.set("cat", cat);
  const p = q.get("p");
  if (p && /^\d{1,4}$/.test(p)) api.set("p", p);
  const qs = api.toString();
  return apiGet<SearchPageResult>(request, `/api/v1/search${qs ? `?${qs}` : ""}`);
}

/** Address of this search with another category (empty = everything) and page. */
function link(q: string, cat: string | null | undefined, page = 1) {
  const parts = [`q=${encodeURIComponent(q)}`];
  if (cat) parts.push(`cat=${encodeURIComponent(cat)}`);
  if (page > 1) parts.push(`p=${page}`);
  return `/search?${parts.join("&")}`;
}

export function meta({ matches, location, loaderData: r }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({
    ...root,
    location,
    title: r?.q.trim() ? `نتائج البحث عن ${r.q}` : "بحث",
    noIndex: true,
  });
}

export default function Search({ loaderData: r, matches }: Route.ComponentProps) {
  const propertiesOn = matches[0].loaderData.site.features.properties;
  const scoped = r.categories.find((c) => c.slug === r.cat) ?? null;
  const cur = (key: string) => ((r.cat ?? "") === key ? "true" : undefined);
  const showPlaces = r.cat !== PROPERTIES_SCOPE;
  const showProperties = (propertiesOn && !r.cat) || r.cat === PROPERTIES_SCOPE;

  return (
    <div className="page list-page">
      <Form method="get" role="search" className="stack" style={{ gap: 8 }}>
        <label className="search-box search-lg">
          <Icon name="search" size={22} stroke={2.2} />
          <span className="sr-only">بحث</span>
          <input
            type="search"
            name="q"
            defaultValue={r.q}
            key={r.q}
            placeholder={propertiesOn ? "دوّر على رقم، محل، أو عقار…" : "دوّر على رقم أو محل…"}
            autoFocus
          />
          <button className="btn btn-primary btn-sm" type="submit">
            بحث
          </button>
        </label>
        <label className="sr-only" htmlFor="cat">
          التصنيف
        </label>
        <select
          id="cat"
          name="cat"
          className="input input-round search-cat"
          defaultValue={r.cat ?? ""}
          key={r.cat ?? ""}
          onChange={(e) => e.currentTarget.form?.requestSubmit()}
        >
          <option value="">كل التصنيفات</option>
          {r.categories.map((c) => (
            <option key={c.slug} value={c.slug}>
              {c.name}
            </option>
          ))}
          {propertiesOn && <option value={PROPERTIES_SCOPE}>عقارات</option>}
        </select>
      </Form>

      {r.searched ? (
        <>
          {r.chips.length > 0 && (
            <Chips label="تصفية حسب التصنيف">
              <Link className="chip" to={link(r.q, null)} aria-current={cur("")}>
                الكل ({r.allTotal})
              </Link>
              {r.chips.map((chip) => (
                <Link key={chip.key} className="chip" to={link(r.q, chip.key)} aria-current={cur(chip.key)}>
                  {chip.label} ({chip.count})
                </Link>
              ))}
            </Chips>
          )}

          {showPlaces && (
            <section className="stack" aria-labelledby="dir-res">
              <div className="section-title">
                <h2 id="dir-res">
                  من {scoped?.name ?? "الدليل"} ({r.placesTotal})
                </h2>
              </div>
              {r.placesTotal === 0 ? (
                <div className="card empty">
                  مفيش أماكن بالاسم ده{scoped ? " في التصنيف ده." : "."}
                  {scoped && (
                    <>
                      <br />
                      <Link to={link(r.q, null)}>دوّر في كل التصنيفات</Link>
                    </>
                  )}
                </div>
              ) : r.places.length === 0 ? (
                <div className="card empty">خلصت نتائج الدليل.</div>
              ) : (
                <div className="place-list">
                  {r.places.map((p) => (
                    <PlaceCard key={p.id} place={p} />
                  ))}
                </div>
              )}
            </section>
          )}

          {showProperties && (
            <section className="stack" aria-labelledby="prop-res">
              <div className="section-title">
                <h2 id="prop-res">من العقارات ({r.propertiesTotal})</h2>
              </div>
              {r.propertiesTotal === 0 ? (
                <div className="card empty">مفيش عقارات مطابقة.</div>
              ) : r.properties.length === 0 ? (
                <div className="card empty">خلصت نتائج العقارات.</div>
              ) : (
                <div className="prop-list">
                  {r.properties.map((p) => (
                    <PropertyCard key={p.id} property={p} />
                  ))}
                </div>
              )}
            </section>
          )}

          <Pager page={r.page} pages={r.pages} link={(n) => link(r.q, r.cat, n)} />
        </>
      ) : (
        <p className="muted">اكتب اسم محل، خدمة (زي "صيدلية" أو "سباك")، أو منطقة. تقدر كمان تختار تصنيف من القايمة.</p>
      )}
    </div>
  );
}
