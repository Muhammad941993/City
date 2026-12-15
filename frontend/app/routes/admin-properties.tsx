// /admin/properties — find and open any listing (port of Admin/Properties/Index.cshtml).
import { Form, Link } from "react-router";
import type { Route } from "./+types/admin-properties";
import { AdminNav } from "~/components/AdminNav";
import { Icon } from "~/components/Icon";
import { adminCall } from "~/lib/api.server";
import { pageMeta } from "~/lib/meta";
import type { AdminPropertyRow } from "~/lib/types";

const STATUSES: [string, string][] = [
  ["Pending", "قيد المراجعة"],
  ["Published", "منشور"],
  ["Rejected", "مرفوض"],
  ["Closed", "تم البيع / التأجير"],
  ["Expired", "منتهي"],
];

export async function loader({ request }: Route.LoaderArgs) {
  const q = new URL(request.url).searchParams;
  const api = new URLSearchParams();
  const text = q.get("q")?.trim().slice(0, 100);
  if (text) api.set("q", text);
  const status = q.get("status");
  if (status && STATUSES.some(([k]) => k === status)) api.set("status", status);
  const qs = api.toString();
  const rows = await adminCall<AdminPropertyRow[]>(request, "GET", `/api/v1/admin/properties${qs ? `?${qs}` : ""}`);
  return { rows: rows.data ?? [], q: text ?? "", status: status ?? "" };
}

export function meta({ matches, location }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({ ...root, location, title: "إدارة العقارات", noIndex: true });
}

export default function AdminProperties({ loaderData: d }: Route.ComponentProps) {
  return (
    <div className="page">
      <AdminNav current="properties" />
      <div className="row wrap-row">
        <h1 style={{ flex: "1 1 auto" }}>العقارات</h1>
        <Link className="btn btn-primary" to="/admin/properties/edit">
          <Icon name="plus" size={20} stroke={2.4} /> إضافة عقار
        </Link>
      </div>
      <Form method="get" className="card pad inline-form">
        <input className="input" name="q" defaultValue={d.q} placeholder="اسم المعلن، الرقم، المنطقة، رقم الإعلان" aria-label="بحث" />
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
              <th>#</th>
              <th>العقار</th>
              <th>السعر</th>
              <th>المعلن</th>
              <th>الحالة</th>
              <th>ينتهي</th>
              <th></th>
            </tr>
          </thead>
          <tbody>
            {d.rows.map((p) => (
              <tr key={p.id}>
                <td>{p.id}</td>
                <td>
                  {p.title}
                  <div className="muted small">{p.area}</div>
                </td>
                <td>{p.priceText}</td>
                <td>
                  {p.advertiserName}
                  <div className="muted small">
                    {p.advertiserText} · <span className="ltr">{p.phoneDisplay}</span>
                  </div>
                </td>
                <td>
                  {p.statusText}
                  {p.isVerified ? " · موثّق" : ""}
                  {p.isFeatured ? " · مميز" : ""}
                </td>
                <td>{p.expiresText}</td>
                <td>
                  <Link className="btn btn-sm" to={`/admin/properties/edit/${p.id}`}>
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
