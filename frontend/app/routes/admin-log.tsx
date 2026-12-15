// /admin/log — read-only history of what admins did (port of Admin/Log.cshtml).
import { Form, Link } from "react-router";
import type { Route } from "./+types/admin-log";
import { AdminNav } from "~/components/AdminNav";
import { adminCall } from "~/lib/api.server";
import { pageMeta } from "~/lib/meta";
import type { AdminLogPage } from "~/lib/types";

export async function loader({ request }: Route.LoaderArgs) {
  const q = new URL(request.url).searchParams;
  const api = new URLSearchParams();
  const action = q.get("action");
  if (action && /^[a-z_.]{1,40}$/.test(action)) api.set("action", action);
  const p = q.get("p");
  if (p && /^\d{1,6}$/.test(p)) api.set("p", p);
  const qs = api.toString();
  const res = await adminCall<AdminLogPage>(request, "GET", `/api/v1/admin/log${qs ? `?${qs}` : ""}`);
  return res.data!;
}

export function meta({ matches, location }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({ ...root, location, title: "سجل الإجراءات", noIndex: true });
}

export default function AdminLog({ loaderData: d }: Route.ComponentProps) {
  const pageUrl = (p: number) => `?p=${p}${d.action ? `&action=${encodeURIComponent(d.action)}` : ""}`;
  return (
    <div className="page">
      <AdminNav current="log" />
      <section className="card pad stack">
        <h2>سجل الإجراءات</h2>
        <p className="muted small">كل اللي اتعمل من لوحة التحكم: مين عمل إيه وإمتى. السجل للقراءة فقط.</p>
        <Form method="get" className="inline-form">
          <label className="sr-only" htmlFor="action">
            نوع الإجراء
          </label>
          <select id="action" name="action" className="input" defaultValue={d.action ?? ""} onChange={(e) => e.currentTarget.form?.requestSubmit()}>
            <option value="">كل الإجراءات</option>
            {d.actions.map((a) => (
              <option key={a.key} value={a.key}>
                {a.label}
              </option>
            ))}
          </select>
          <noscript>
            <button className="btn btn-sm" type="submit">
              تصفية
            </button>
          </noscript>
        </Form>
      </section>

      <div className="card table-wrap">
        <table className="list">
          <thead>
            <tr>
              <th>الوقت</th>
              <th>الأدمن</th>
              <th>الإجراء</th>
              <th>التفاصيل</th>
            </tr>
          </thead>
          <tbody>
            {d.items.map((e) => (
              <tr key={e.id}>
                <td className="small">
                  {e.dateText} <span className="muted ltr">{e.timeText}</span>
                </td>
                <td className="small ltr">{e.admin}</td>
                <td>{e.actionLabel}</td>
                <td>
                  {e.summary}
                  {e.targetUrl && (
                    <>
                      {" · "}
                      <Link to={e.targetUrl}>فتح</Link>
                    </>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
        {d.items.length === 0 && <div className="empty">مفيش إجراءات مسجلة لسه.</div>}
      </div>

      {d.pages > 1 && (
        <nav className="pager" aria-label="الصفحات">
          {d.page > 1 && (
            <Link className="btn btn-sm" to={pageUrl(d.page - 1)}>
              السابق
            </Link>
          )}
          <span className="muted small">
            صفحة {d.page} من {d.pages} ({d.total} إجراء)
          </span>
          {d.page < d.pages && (
            <Link className="btn btn-sm" to={pageUrl(d.page + 1)}>
              التالي
            </Link>
          )}
        </nav>
      )}
    </div>
  );
}
