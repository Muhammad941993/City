// /properties — listings for sale or rent with filters, 20 per page (?p=). Port of Properties/Index.cshtml.
// The filters are a sidebar on desktop and a bottom sheet on phones (was data-sheet-* in site.js).
import { useEffect, useState } from "react";
import { Form, Link, useSearchParams } from "react-router";
import type { Route } from "./+types/properties";
import type { RouteHandle } from "~/root";
import { Icon } from "~/components/Icon";
import { Pager } from "~/components/Pager";
import { PropertyCard } from "~/components/PropertyCard";
import { apiGet } from "~/lib/api";
import { pageMeta } from "~/lib/meta";
import {
  ADVERTISERS,
  PROPERTY_SORTS,
  PROPERTY_TYPES,
  cleanPropertyQuery,
  hasAdvancedFilters,
  propertiesLink,
} from "~/lib/properties";
import type { AreaItem, PropertyCard as Property } from "~/lib/types";

export const handle: RouteHandle = { nav: "properties" };

type Paged = { items: Property[]; total: number; page: number; pages: number };

export async function clientLoader({ request }: Route.LoaderArgs) {
  const qs = cleanPropertyQuery(new URL(request.url).searchParams).toString();
  const [list, areas] = await Promise.all([
    apiGet<Paged>(request, `/api/v1/properties${qs ? `?${qs}` : ""}`),
    apiGet<AreaItem[]>(request, "/api/v1/areas"),
  ]);
  return { list, areas };
}

/** The page heading, e.g. "شقة للإيجار في وسط البلد" (also used for the title and description). */
function headingOf(q: URLSearchParams, areas: AreaItem[]) {
  const rent = q.get("purpose") === "Rent";
  const wanted = q.get("kind") === "Wanted";
  const type = PROPERTY_TYPES[q.get("type") ?? ""];
  const area = areas.find((a) => String(a.id) === q.get("area"))?.name;
  const base = wanted
    ? `مطلوب ${type ?? "عقار"} ${rent ? "للإيجار" : "للشراء"}`
    : q.get("kind") === "Offer"
      ? `${type ?? "عقارات"} ${rent ? "للإيجار" : "للبيع"}`
      : `${type ?? "عقارات"} ${rent ? "للإيجار" : "للبيع"} (معروض ومطلوب)`;
  return base + (area ? ` في ${area}` : "");
}

export function meta({ matches, location, loaderData }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root || !loaderData) return [];
  const q = cleanPropertyQuery(new URLSearchParams(location.search));
  const heading = headingOf(q, loaderData.areas);
  return pageMeta({
    ...root,
    location,
    title: heading,
    description: `${heading} في ${root.site.cityName} من المالك مباشرة أو سمسار، بالسعر والمساحة والصور وزر واتساب.`,
  });
}

export default function Properties({ loaderData: { list, areas } }: Route.ComponentProps) {
  const [raw] = useSearchParams();
  const q = cleanPropertyQuery(raw);
  const rent = q.get("purpose") === "Rent";
  const wanted = q.get("kind") === "Wanted";
  const advanced = hasAdvancedFilters(q);
  const [open, setOpen] = useState(false);

  // Bottom sheet on phones: Escape closes it and the page behind it does not scroll.
  useEffect(() => {
    document.body.style.overflow = open ? "hidden" : "";
    if (!open) return;
    const onKey = (e: KeyboardEvent) => e.key === "Escape" && setOpen(false);
    document.addEventListener("keydown", onKey);
    return () => {
      document.removeEventListener("keydown", onKey);
      document.body.style.overflow = "";
    };
  }, [open]);

  const pageLink = (n: number) => {
    const base = propertiesLink(q);
    return n > 1 ? `${base}${base.includes("?") ? "&" : "?"}p=${n}` : base;
  };

  return (
    <div className="page">
      <div className="row">
        <h1 style={{ flex: "1 1 auto" }}>{headingOf(q, areas)}</h1>
        <Link className="btn btn-primary btn-sm" to="/properties/add">
          <Icon name="plus" size={18} stroke={2.4} /> أضف عقار
        </Link>
      </div>

      <nav className="tabs card" aria-label="بيع أو إيجار" style={{ padding: 5 }}>
        <Link to={propertiesLink(q, { purpose: null })} aria-current={!rent ? "true" : undefined}>
          للبيع
        </Link>
        <Link to={propertiesLink(q, { purpose: "Rent" })} aria-current={rent ? "true" : undefined}>
          للإيجار
        </Link>
      </nav>

      <div className="side-col">
        <div>
          <button
            className="btn btn-block filters-toggle"
            type="button"
            aria-controls="filters"
            aria-expanded={open}
            onClick={() => setOpen(true)}
          >
            <Icon name="filter" size={20} /> الفلاتر والترتيب
            {advanced && <span className="badge badge-verified">مفعّلة</span>}
          </button>
          <Form
            id="filters"
            className={`filters card stack sticky${open ? " open" : ""}`}
            method="get"
            aria-label="الفلاتر"
            onSubmit={() => setOpen(false)}
            key={q.toString()}
          >
            <div className="sheet-head">
              <h2>دوّر على عقار</h2>
              <button className="icon-btn" type="button" aria-label="إغلاق" onClick={() => setOpen(false)}>
                <Icon name="close" size={22} stroke={2.4} />
              </button>
            </div>
            {rent && <input type="hidden" name="purpose" value="Rent" />}
            <label className="field">
              عايز تشوف إيه؟
              <select className="input" name="kind" defaultValue={q.get("kind") ?? ""}>
                <option value="">الكل (معروض ومطلوب)</option>
                <option value="Offer">عقارات معروضة</option>
                <option value="Wanted">مطلوب (ناس بتدوّر على عقار)</option>
              </select>
            </label>
            <label className="field">
              إيه النوع؟
              <select className="input" name="type" defaultValue={q.get("type") ?? ""}>
                <option value="">كل الأنواع</option>
                {Object.entries(PROPERTY_TYPES).map(([k, v]) => (
                  <option key={k} value={k}>
                    {v}
                  </option>
                ))}
              </select>
            </label>
            <label className="field">
              فين؟
              <select className="input" name="area" defaultValue={q.get("area") ?? ""}>
                <option value="">كل المناطق</option>
                {areas.map((a) => (
                  <option key={a.id} value={a.id}>
                    {a.name}
                  </option>
                ))}
              </select>
            </label>
            <fieldset className="stack" style={{ border: 0, padding: 0, margin: 0 }}>
              <legend className="field" style={{ marginBottom: 4 }}>
                {wanted ? "الميزانية (جنيه)" : "السعر (جنيه)"}
                {rent ? " — شهرياً" : ""}
              </legend>
              <div className="grid-2">
                <label>
                  <span className="sr-only">من</span>
                  <input className="input" name="minPrice" inputMode="numeric" placeholder="من" defaultValue={q.get("minPrice") ?? ""} />
                </label>
                <label>
                  <span className="sr-only">إلى</span>
                  <input className="input" name="maxPrice" inputMode="numeric" placeholder="إلى" defaultValue={q.get("maxPrice") ?? ""} />
                </label>
              </div>
            </fieldset>
            <fieldset className="stack" style={{ border: 0, padding: 0, margin: 0 }}>
              <legend className="field" style={{ marginBottom: 4 }}>
                {wanted ? "أقل مساحة مطلوبة (متر)" : "المساحة (متر)"}
              </legend>
              <div className="grid-2">
                <label>
                  <span className="sr-only">من</span>
                  <input className="input" name="minSize" inputMode="numeric" placeholder="من" defaultValue={q.get("minSize") ?? ""} />
                </label>
                <label>
                  <span className="sr-only">إلى</span>
                  <input className="input" name="maxSize" inputMode="numeric" placeholder="إلى" defaultValue={q.get("maxSize") ?? ""} />
                </label>
              </div>
            </fieldset>
            {!wanted && (
              <label className="field">
                المعلن
                <select className="input" name="advertiser" defaultValue={q.get("advertiser") ?? ""}>
                  <option value="">مالك أو سمسار</option>
                  <option value={ADVERTISERS[0]}>من المالك فقط</option>
                  <option value={ADVERTISERS[1]}>سمسار</option>
                </select>
              </label>
            )}
            <label className="field">
              الترتيب
              <select className="input" name="sort" defaultValue={q.get("sort") ?? ""}>
                {Object.entries(PROPERTY_SORTS).map(([k, v]) => (
                  <option key={k} value={k === "Newest" ? "" : k}>
                    {v}
                  </option>
                ))}
              </select>
            </label>
            <button className="btn btn-primary btn-block" type="submit">
              عرض النتائج
            </button>
            {advanced && (
              <Link className="btn btn-ghost btn-block" to={rent ? "/properties?purpose=Rent" : "/properties"}>
                امسح الفلاتر
              </Link>
            )}
          </Form>
          {open && <div className="sheet-backdrop" onClick={() => setOpen(false)} />}
        </div>

        <section className="stack" aria-live="polite">
          <div className="muted">
            لقينا <b style={{ color: "var(--text)" }}>{list.total}</b> {wanted ? "طلب" : q.get("kind") === "Offer" ? "عقار" : "إعلان"}
          </div>
          {list.items.length === 0 ? (
            <div className="card empty">{wanted ? "مفيش طلبات بالمواصفات دي. جرب تغيّر الفلاتر." : "مفيش عقارات بالمواصفات دي. جرب تغيّر الفلاتر."}</div>
          ) : (
            <div className="prop-list">
              {list.items.map((p) => (
                <PropertyCard key={p.id} property={p} />
              ))}
            </div>
          )}
          <Pager page={list.page} pages={list.pages} link={pageLink} />
        </section>
      </div>
    </div>
  );
}
