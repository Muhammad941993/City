// /admin/suggestions — publish, hide or delete visitor suggestions (port of Admin/Suggestions/Index.cshtml).
// Every button posts to this page's action; the API's answer (a short message) is shown above the list.
import { Form, Link, data, useActionData, useNavigation } from "react-router";
import type { Route } from "./+types/admin-suggestions";
import { AdminNav } from "~/components/AdminNav";
import { adminCall } from "~/lib/api";
import { pageMeta } from "~/lib/meta";
import type { ActionMessage, AdminSuggestionList } from "~/lib/types";

const TABS = ["new", "public", "all"];
const SORTS = ["new", "votes"];

export async function clientLoader({ request }: Route.LoaderArgs) {
  const q = new URL(request.url).searchParams;
  const api = new URLSearchParams();
  const tab = q.get("tab");
  if (tab && TABS.includes(tab)) api.set("tab", tab);
  const sort = q.get("sort");
  if (sort && SORTS.includes(sort)) api.set("sort", sort);
  const p = q.get("p");
  if (p && /^\d{1,6}$/.test(p)) api.set("p", p);
  const qs = api.toString();
  const res = await adminCall<AdminSuggestionList>(request, "GET", `/api/v1/admin/suggestions${qs ? `?${qs}` : ""}`);
  return res.data!;
}

export async function clientAction({ request }: Route.ActionArgs) {
  const form = await request.formData();
  const intent = String(form.get("intent") ?? "");
  const [rowIntent, rowId] = String(form.get("row") ?? "").split(":");
  const base = "/api/v1/admin/suggestions";
  let res;
  if (rowIntent && ["publish", "hide", "delete"].includes(rowIntent) && /^\d{1,9}$/.test(rowId ?? "")) {
    res = await adminCall<ActionMessage>(request, "POST", `${base}/${rowId}/${rowIntent}`, undefined, { allowMissing: true });
  } else if (intent === "purge") {
    res = await adminCall<ActionMessage>(request, "POST", `${base}/purge-old`);
  } else if (intent === "bulk") {
    const ids = form.getAll("ids").map((v) => Number(v)).filter((n) => Number.isInteger(n) && n > 0);
    res = await adminCall<ActionMessage>(request, "POST", `${base}/bulk`, { action: String(form.get("action") ?? ""), ids });
  } else {
    throw data("Bad Request", { status: 400 });
  }
  return { message: res.data?.message ?? "تم تنفيذ الإجراء من قبل.", ok: res.status < 400 };
}

export function meta({ matches, location }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({ ...root, location, title: "اقتراحات الزوار", noIndex: true });
}

export default function AdminSuggestions({ loaderData: d }: Route.ComponentProps) {
  const result = useActionData<typeof clientAction>();
  const busy = useNavigation().state !== "idle";
  const url = (o: { tab?: string; sort?: string; p?: number }) => `?tab=${o.tab ?? d.tab}&sort=${o.sort ?? d.sort}${o.p ? `&p=${o.p}` : ""}`;

  return (
    <div className="page">
      <AdminNav current="suggestions" />
      {result && (
        <div className={`notice ${result.ok ? "notice-ok" : "notice-err"}`} role="status">
          {result.message}
        </div>
      )}

      <section className="card">
        <div className="pad stack" style={{ gap: 10 }}>
          <h2>اقتراحات الزوار</h2>
          <p className="muted small">
            الاقتراح الجديد مخفي عن الكل غير حضرتك. لما تنشره بيظهر في صفحة <Link to="/suggestions">/suggestions</Link> والزوار يصوتوا عليه.
          </p>
          <nav className="chips" aria-label="تصفية">
            <Link className="chip" to={url({ tab: "new" })} aria-current={d.tab === "new" ? "true" : undefined}>
              جديدة ({d.newCount})
            </Link>
            <Link className="chip" to={url({ tab: "public" })} aria-current={d.tab === "public" ? "true" : undefined}>
              منشورة ({d.publicCount})
            </Link>
            <Link className="chip" to={url({ tab: "all" })} aria-current={d.tab === "all" ? "true" : undefined}>
              الكل
            </Link>
            <span style={{ marginInlineStart: "auto" }} />
            <Link className="chip" to={url({ sort: "new" })} aria-current={d.sort === "new" ? "true" : undefined}>
              الأحدث
            </Link>
            <Link className="chip" to={url({ sort: "votes" })} aria-current={d.sort === "votes" ? "true" : undefined}>
              الأكثر تصويتًا
            </Link>
          </nav>
        </div>

        {d.items.length === 0 ? (
          <div className="empty">مفيش اقتراحات هنا.</div>
        ) : (
          <>
            <Form method="post" id="bulk" preventScrollReset>
              <input type="hidden" name="intent" value="bulk" />
              <div className="pad inline-form" style={{ borderTop: "1px solid var(--line)" }}>
                <label className="inline-form" style={{ gap: 6 }}>
                  <input
                    type="checkbox"
                    onChange={(e) => e.currentTarget.form?.querySelectorAll<HTMLInputElement>(".row-check").forEach((c) => (c.checked = e.currentTarget.checked))}
                  />{" "}
                  تحديد الكل
                </label>
                <button className="btn btn-sm btn-primary" name="action" value="publish" disabled={busy}>
                  نشر المحدد
                </button>
                <button className="btn btn-sm" name="action" value="hide" disabled={busy}>
                  إخفاء المحدد
                </button>
                <button
                  className="btn btn-sm btn-danger"
                  name="action"
                  value="delete"
                  disabled={busy}
                  onClick={(e) => !window.confirm("حذف الاقتراحات المحددة نهائيًا؟") && e.preventDefault()}
                >
                  حذف المحدد
                </button>
              </div>
              {d.items.map((s) => (
                <div className="sugg-row" key={s.id}>
                  <input type="checkbox" name="ids" value={s.id} className="row-check" aria-label="تحديد" />
                  <div className="sugg-text">
                    <div>{s.text}</div>
                    <div className="muted small">
                      {s.ago} · {s.votes} صوت · <span className={`badge ${s.isPublic ? "badge-owner" : "badge-broker"}`}>{s.isPublic ? "منشور" : "مخفي"}</span>
                    </div>
                  </div>
                  <div className="inline-form">
                    {s.isPublic ? (
                      <button className="btn btn-sm" name="row" value={`hide:${s.id}`}>
                        إخفاء
                      </button>
                    ) : (
                      <button className="btn btn-sm btn-primary" name="row" value={`publish:${s.id}`}>
                        نشر
                      </button>
                    )}
                    <button
                      className="btn btn-sm btn-danger"
                      name="row"
                      value={`delete:${s.id}`}
                      onClick={(e) => !window.confirm("حذف الاقتراح نهائيًا؟") && e.preventDefault()}
                    >
                      حذف
                    </button>
                  </div>
                </div>
              ))}
            </Form>
          </>
        )}

        {d.pages > 1 && (
          <nav className="pad inline-form" aria-label="الصفحات" style={{ borderTop: "1px solid var(--line)" }}>
            {d.page > 1 && (
              <Link className="btn btn-sm" to={url({ p: d.page - 1 })}>
                السابق
              </Link>
            )}
            <span className="muted">
              صفحة {d.page} من {d.pages}
            </span>
            {d.page < d.pages && (
              <Link className="btn btn-sm" to={url({ p: d.page + 1 })}>
                التالي
              </Link>
            )}
          </nav>
        )}

        <Form
          method="post"
          className="pad inline-form"
          style={{ borderTop: "1px solid var(--line)" }}
          preventScrollReset
          onSubmit={(e) => !window.confirm("حذف كل الاقتراحات المخفية اللي عدى عليها أكتر من 30 يوم؟") && e.preventDefault()}
        >
          <input type="hidden" name="intent" value="purge" />
          <button className="btn btn-sm btn-danger">حذف المخفي الأقدم من 30 يوم</button>
          <span className="muted small">للتنظيف لو الاقتراحات كترت. اللي اتنشر مش بيتأثر.</span>
        </Form>
      </section>
    </div>
  );
}
