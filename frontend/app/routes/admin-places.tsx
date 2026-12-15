// /admin/places — find and open any place (port of Admin/Places/Index.cshtml).
import { Form, Link } from "react-router";
import type { Route } from "./+types/admin-places";
import { AdminNav } from "~/components/AdminNav";
import { Icon } from "~/components/Icon";
import { adminCall } from "~/lib/api.server";
import { pageMeta } from "~/lib/meta";
import type { AdminPlaceRow, PlaceFormOptions } from "~/lib/types";
import { apiGet } from "~/lib/api.server";

const STATUSES: [string, string][] = [
  ["Pending", "قيد المراجعة"],
  ["Published", "منشور"],
  ["Rejected", "مرفوض"],
];

export async function loader({ request }: Route.LoaderArgs) {
  const q = new URL(request.url).searchParams;
  const api = new URLSearchParams();
  const text = q.get("q")?.trim().slice(0, 100);
  if (text) api.set("q", text);
  const cat = q.get("category");
  if (cat && /^\d{1,9}$/.test(cat)) api.set("category", cat);
  const status = q.get("status");
  if (status && STATUSES.some(([k]) => k === status)) api.set("status", status);
  const qs = api.toString();
  const [rows, options] = await Promise.all([
    adminCall<AdminPlaceRow[]>(request, "GET", `/api/v1/admin/places${qs ? `?${qs}` : ""}`),
    apiGet<PlaceFormOptions>(request, "/api/v1/forms/place"),
  ]);
  return { rows: rows.data ?? [], categories: options.categories, q: text ?? "", category: cat ?? "", status: status ?? "" };
}

export function meta({ matches, location }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({ ...root, location, title: "إدارة المحلات والخدمات", noIndex: true });
}

export default function AdminPlaces({ loaderData: d }: Route.ComponentProps) {
  return (
    <div className="page">
      <AdminNav current="places" />
      <div className="row wrap-row">
        <h1 style={{ flex: "1 1 auto" }}>المحلات والخدمات</h1>
        <Link className="btn btn-primary" to="/admin/places/edit">
          <Icon name="plus" size={20} stroke={2.4} /> إضافة مكان
        </Link>
      </div>
      <Form method="get" className="card pad inline-form">
        <input className="input" name="q" defaultValue={d.q} placeholder="الاسم أو الرقم" aria-label="بحث" />
        <select className="input" name="category" defaultValue={d.category} aria-label="التصنيف">
          <option value="">كل التصنيفات</option>
          {d.categories.map((c) => (
            <option key={c.id} value={c.id}>
              {c.name}
            </option>
          ))}
        </select>
        <select className="input" name="status" defaultValue={d.status} aria-label="الحالة">
          <option value="">كل الحالات</option>
          {STATUSES.map(([k, v]) => (
            <option key={k} value={k}>
              {v}
            </option>
          ))}
        </select>
        <button className="btn btn-sm" type="submit">
          بحث
        </button>
      </Form>
      <div className="card table-wrap">
        <table className="list">
          <thead>
            <tr>
              <th>الاسم</th>
              <th>التصنيف</th>
              <th>الرقم</th>
              <th>الحالة</th>
              <th>آخر تحديث</th>
              <th></th>
            </tr>
          </thead>
          <tbody>
            {d.rows.map((p) => (
              <tr key={p.id}>
                <td>
                  {p.name}
                  <div className="muted small">{p.area}</div>
                </td>
                <td>{p.category}</td>
                <td className="ltr">{p.phoneDisplay}</td>
                <td>
                  {p.statusText}
                  {p.isVerified ? " · موثّق" : ""}
                </td>
                <td>{p.updatedText}</td>
                <td>
                  <Link className="btn btn-sm" to={`/admin/places/edit/${p.id}`}>
                    إدارة
                  </Link>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
        {d.rows.length === 0 && <div className="empty">مفيش نتائج.</div>}
      </div>
    </div>
  );
}
