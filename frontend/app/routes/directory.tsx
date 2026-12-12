// /directory: every top-level category with its number of places and its sub-categories (port of Directory/Index).
import { Form, Link } from "react-router";
import type { Route } from "./+types/directory";
import type { RouteHandle } from "~/root";
import { Chips } from "~/components/Chips";
import { Icon } from "~/components/Icon";
import { apiGet } from "~/lib/api.server";
import { pageMeta } from "~/lib/meta";
import type { CategoryItem } from "~/lib/types";

export const handle: RouteHandle = { nav: "directory" };

export async function loader({ request }: Route.LoaderArgs) {
  return apiGet<CategoryItem[]>(request, "/api/v1/directory");
}

export function meta({ matches, location }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({
    ...root,
    location,
    title: "أرقام وخدمات",
    description: `كل أرقام المحلات والخدمات في ${root.site.cityName}: صيدليات، دكاترة، حرفيين، مطاعم، خدمات حكومية وطوارئ.`,
  });
}

export default function Directory({ loaderData: categories }: Route.ComponentProps) {
  return (
    <div className="page">
      <h1>أرقام وخدمات</h1>
      <Form action="/search" method="get" role="search">
        <label className="search-box search-lg">
          <Icon name="search" size={22} stroke={2.2} />
          <span className="sr-only">بحث</span>
          <input type="search" name="q" placeholder="اسم المحل أو الخدمة…" />
        </label>
      </Form>
      <div className="stack">
        {categories.map((c) => (
          <section key={c.id} className="card pad stack">
            <Link className="row" to={`/directory/${c.slug}`} style={{ textDecoration: "none", color: "inherit" }}>
              <span className="cat-icon" style={{ background: c.tone.bg, color: c.tone.fg }}>
                <Icon name={c.icon} size={28} />
              </span>
              <span style={{ flex: "1 1 auto" }}>
                <span style={{ display: "block", fontWeight: 700, fontSize: 19 }}>{c.name}</span>
                <span className="muted small">{c.count ?? 0} مكان</span>
              </span>
              <Icon name="back" size={20} />
            </Link>
            {c.children && c.children.length > 0 && (
              <Chips>
                {c.children.map((s) => (
                  <Link key={s.id} className="chip" to={`/directory/${c.slug}?sub=${s.id}`}>
                    {s.name}
                  </Link>
                ))}
              </Chips>
            )}
          </section>
        ))}
      </div>
      <Link className="btn btn-primary" to="/places/add">
        <Icon name="plus" size={20} stroke={2.4} /> عندك محل أو خدمة؟ أضفها مجاناً
      </Link>
    </div>
  );
}
