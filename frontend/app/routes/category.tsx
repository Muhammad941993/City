// /directory/:slug — one category's places, narrowed by sub-category (?sub=) and district (?area=), 15 per page (?p=).
// Port of Directory/Category.cshtml.
import { Form, Link } from "react-router";
import type { Route } from "./+types/category";
import type { RouteHandle } from "~/root";
import { Chips } from "~/components/Chips";
import { Icon } from "~/components/Icon";
import { Pager } from "~/components/Pager";
import { PlaceCard } from "~/components/PlaceCard";
import { apiGet } from "~/lib/api.server";
import { pageMeta } from "~/lib/meta";
import type { CategoryPageResult } from "~/lib/types";

export const handle: RouteHandle = { nav: "directory" };

export async function loader({ request, params }: Route.LoaderArgs) {
  const q = new URL(request.url).searchParams;
  const api = new URLSearchParams();
  for (const key of ["sub", "area", "p"]) {
    const v = q.get(key);
    if (v && /^\d+$/.test(v)) api.set(key, v); // only whole numbers, like the Razor page's int? binding
  }
  const qs = api.toString();
  return apiGet<CategoryPageResult>(request, `/api/v1/directory/${encodeURIComponent(params.slug)}${qs ? `?${qs}` : ""}`);
}

/** Address of this category with the given filters (empty values left out). */
function link(slug: string, sub: number | null | undefined, area: number | null | undefined, page?: number) {
  const q: string[] = [];
  if (sub != null) q.push(`sub=${sub}`);
  if (area != null) q.push(`area=${area}`);
  if (page && page > 1) q.push(`p=${page}`);
  return `/directory/${slug}` + (q.length ? `?${q.join("&")}` : "");
}

/** The selected sub-category, only when it really belongs to this category. */
function selectedSub(r: CategoryPageResult) {
  return r.category.children?.find((s) => s.id === r.sub) ?? null;
}

export function meta({ matches, location, loaderData: r }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root || !r) return [];
  const c = r.category;
  const sub = selectedSub(r);
  return pageMeta({
    ...root,
    location,
    title: sub ? `${sub.name} — ${c.name}` : c.name,
    description: `أرقام ${sub?.name ?? c.name} في ${root.site.cityName} مع زر اتصال وواتساب ومواعيد العمل.`,
    // Sub-category pages stay indexable (each has its own canonical address). District-filtered lists are thin
    // duplicates of those, so they are noindex and stay out of the way.
    noIndex: r.area != null,
    canonicalPath: link(c.slug, sub?.id, null, r.places.page),
  });
}

export default function Category({ loaderData: r }: Route.ComponentProps) {
  const c = r.category;
  const sub = selectedSub(r)?.id ?? null;
  const { items, page, pages } = r.places;

  return (
    <div className="page list-page">
      <div className="row">
        <Link className="icon-btn" to="/directory" aria-label="رجوع لكل التصنيفات">
          <Icon name="back" size={22} stroke={2.4} />
        </Link>
        <h1>{c.name}</h1>
      </div>

      <section className="card pad stack">
        {c.children && c.children.length > 0 && (
          <Chips label="التصنيفات الفرعية">
            <Link className="chip" to={link(c.slug, null, r.area)} aria-current={sub === null ? "true" : undefined}>
              الكل
            </Link>
            {c.children.map((s) => (
              <Link key={s.id} className="chip" to={link(c.slug, s.id, r.area)} aria-current={sub === s.id ? "true" : undefined}>
                {s.name}
              </Link>
            ))}
          </Chips>
        )}
        <Form method="get" className="inline-form">
          {sub !== null && <input type="hidden" name="sub" value={sub} />}
          <label className="sr-only" htmlFor="area">
            المنطقة
          </label>
          <select
            id="area"
            name="area"
            className="input input-round"
            defaultValue={r.area ?? ""}
            key={r.area ?? ""}
            onChange={(e) => e.currentTarget.form?.requestSubmit()}
          >
            <option value="">كل المناطق</option>
            {r.areas.map((a) => (
              <option key={a.id} value={a.id}>
                {a.name}
              </option>
            ))}
          </select>
          <noscript>
            <button className="btn btn-sm" type="submit">
              عرض
            </button>
          </noscript>
        </Form>
      </section>

      {items.length === 0 ? (
        <div className="card empty">
          مفيش أماكن هنا لسه.
          <br />
          <Link to="/places/add">تعرف مكان؟ أضفه</Link>
        </div>
      ) : (
        <>
          <div className="place-list">
            {items.map((p) => (
              <PlaceCard key={p.id} place={p} />
            ))}
          </div>
          <Pager page={page} pages={pages} link={(n) => link(c.slug, sub, r.area, n)} />
        </>
      )}
    </div>
  );
}
