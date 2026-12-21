// /admin — the review queue: new listings and corrections, listings about to expire, visitor reports (port of Admin/Index.cshtml).
// Every button is a small form; the action sends it to the admin API, which runs the same moderation as the Razor page.
import { Form, Link, data, redirect, useSearchParams } from "react-router";
import type { Route } from "./+types/admin";
import { AdminNav } from "~/components/AdminNav";
import { Icon } from "~/components/Icon";
import { adminCall, photoUrl } from "~/lib/api";
import { DONE_MESSAGES } from "~/lib/admin";
import { pageMeta } from "~/lib/meta";
import type { AdminQueue } from "~/lib/types";

export async function clientLoader({ request }: Route.LoaderArgs) {
  const res = await adminCall<AdminQueue>(request, "GET", "/api/v1/admin/queue");
  return res.data!;
}

/** The queue buttons: what each does on the API, and which message to show afterwards. */
const ACTIONS: Record<string, { path: (id: string) => string; done: string; reason?: boolean; days?: boolean }> = {
  approveProperty: { path: (id) => `/api/v1/admin/properties/${id}/approve`, done: "propertyApproved", days: true },
  rejectProperty: { path: (id) => `/api/v1/admin/properties/${id}/reject`, done: "propertyRejected", reason: true },
  renewProperty: { path: (id) => `/api/v1/admin/properties/${id}/renew`, done: "propertyRenewed", days: true },
  closeProperty: { path: (id) => `/api/v1/admin/properties/${id}/close`, done: "propertyClosed" },
  approvePlace: { path: (id) => `/api/v1/admin/places/${id}/approve`, done: "placeApproved" },
  rejectPlace: { path: (id) => `/api/v1/admin/places/${id}/reject`, done: "placeRejected", reason: true },
  resolveReport: { path: (id) => `/api/v1/admin/reports/${id}/resolve`, done: "" },
  hidePlace: { path: (id) => `/api/v1/admin/reports/${id}/hide-place`, done: "placeHidden" },
};

export async function clientAction({ request }: Route.ActionArgs) {
  const form = await request.formData();
  const intent = String(form.get("intent") ?? "");
  const id = String(form.get("id") ?? "");
  const act = ACTIONS[intent];
  if (!act || !/^\d{1,9}$/.test(id)) throw data("Bad Request", { status: 400 });
  const days = Number.parseInt(String(form.get("days") ?? ""), 10);
  const body = act.reason
    ? { reason: String(form.get("reason") ?? "").slice(0, 300) }
    : act.days && Number.isFinite(days)
      ? { days }
      : undefined;
  // A missing item (someone else handled it first) is not an error for the admin: the queue just shows the current state.
  await adminCall(request, "POST", act.path(id), body, { allowMissing: true });
  return redirect(act.done ? `/admin?done=${act.done}` : "/admin");
}

export function meta({ matches, location }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({ ...root, location, title: "لوحة التحكم", noIndex: true });
}

/** Approve / renew with an optional number of days (empty = the default from the settings page). */
function ActDays({ intent, id, label, placeholder }: { intent: string; id: number; label: string; placeholder: number }) {
  return (
    <Form method="post" className="inline-form">
      <input type="hidden" name="intent" value={intent} />
      <input type="hidden" name="id" value={id} />
      <input className="input ltr" name="days" type="number" inputMode="numeric" min={1} max={365} placeholder={`${placeholder} يوم`} aria-label="عدد الأيام" style={{ width: 96 }} />
      <button className="btn btn-primary btn-sm">{label}</button>
    </Form>
  );
}

/** A one-button form for a queue action. */
function Act({ intent, id, label, className = "btn btn-sm", confirm }: { intent: string; id: number; label: React.ReactNode; className?: string; confirm?: string }) {
  return (
    <Form method="post" onSubmit={confirm ? (e) => !window.confirm(confirm) && e.preventDefault() : undefined}>
      <input type="hidden" name="intent" value={intent} />
      <input type="hidden" name="id" value={id} />
      <button className={className}>{label}</button>
    </Form>
  );
}

function RejectForm({ intent, id }: { intent: string; id: number }) {
  return (
    <Form method="post" className="inline-form" style={{ flex: "1 1 260px" }}>
      <input type="hidden" name="intent" value={intent} />
      <input type="hidden" name="id" value={id} />
      <input className="input" name="reason" placeholder="سبب الرفض" aria-label="سبب الرفض" maxLength={300} />
      <button className="btn btn-danger btn-sm">رفض</button>
    </Form>
  );
}

export default function Admin({ loaderData: q }: Route.ComponentProps) {
  const [params] = useSearchParams();
  const flash = DONE_MESSAGES[params.get("done") ?? ""];
  const s = q.stats;

  return (
    <div className="page">
      <AdminNav current="queue" />
      {flash && (
        <div className="notice notice-ok" role="status">
          {flash}
        </div>
      )}

      <div className="stat-grid">
        <div className="card stat">
          <div className="n">{s.pending}</div>
          <div className="muted">مستني مراجعة</div>
        </div>
        {q.propertiesEnabled && (
          <div className="card stat">
            <div className="n">{s.publishedProperties}</div>
            <div className="muted">عقار منشور</div>
          </div>
        )}
        <div className="card stat">
          <div className="n">{s.publishedPlaces}</div>
          <div className="muted">مكان في الدليل</div>
        </div>
        <div className="card stat">
          <div className="n">{s.newSuggestions}</div>
          <div className="muted">اقتراح جديد من الزوار</div>
        </div>
        {q.propertiesEnabled && (
          <div className="card stat">
            <div className="n">{s.closedThisMonth}</div>
            <div className="muted">اتباع/اتأجر آخر 30 يوم</div>
          </div>
        )}
      </div>

      {q.propertiesEnabled && (
        <section className="card" aria-labelledby="q-props">
          <div className="pad">
            <h2 id="q-props">عقارات مستنية مراجعة ({q.pendingProperties.length})</h2>
          </div>
          {q.pendingProperties.length === 0 && <div className="empty">مفيش حاجة.</div>}
          {q.pendingProperties.map((p) => (
            <div className="queue-item" key={p.id}>
              <div className="row wrap-row" style={{ alignItems: "flex-start" }}>
                {p.thumbUrl && (
                  <img src={photoUrl(p.thumbUrl)} alt="" width={120} height={90} style={{ borderRadius: 10, objectFit: "cover", width: 120, height: 90 }} />
                )}
                <div style={{ flex: "1 1 220px" }}>
                  <div style={{ fontWeight: 700 }}>
                    {p.title} — {p.priceText}
                  </div>
                  <div className="muted small">
                    {p.area} · {p.imageCount} صور · {p.ago}
                  </div>
                  <div className="small">
                    {p.advertiserName} · <span className="ltr">{p.phoneDisplay}</span> ·{" "}
                    <span className={`badge ${p.isOwner ? "badge-owner" : "badge-broker"}`}>{p.advertiserText}</span>
                  </div>
                  {p.description && (
                    <p className="small muted" style={{ marginTop: 4 }}>
                      {p.description}
                    </p>
                  )}
                </div>
              </div>
              <div className="inline-form">
                <ActDays intent="approveProperty" id={p.id} label="موافقة ونشر" placeholder={q.defaultDays} />
                {p.whatsAppLink && (
                  <a className="btn btn-wa btn-sm" href={p.whatsAppLink} target="_blank" rel="noopener">
                    <Icon name="whatsapp" size={18} /> تواصل
                  </a>
                )}
                <RejectForm intent="rejectProperty" id={p.id} />
              </div>
            </div>
          ))}
        </section>
      )}

      <section className="card" aria-labelledby="q-places">
        <div className="pad">
          <h2 id="q-places">محلات وتعديلات مستنية مراجعة ({q.pendingPlaces.length})</h2>
        </div>
        {q.pendingPlaces.length === 0 && <div className="empty">مفيش حاجة.</div>}
        {q.pendingPlaces.map((p) => (
          <div className="queue-item" key={p.id}>
            <div>
              <div className="row wrap-row">
                <b>{p.name}</b>
                {p.isCorrection && <span className="badge badge-broker">اقتراح تعديل</span>}
                <span className="muted small">
                  {p.category} · {p.area} · {p.ago}
                </span>
              </div>
              <div className="small">
                تليفون: <span className="ltr">{p.phoneDisplay}</span>
                {p.whatsAppDisplay ? ` · واتساب: ${p.whatsAppDisplay}` : ""} · {p.hours}
              </div>
              {p.description && <div className="small muted">{p.description}</div>}
              {p.original && (
                <div className="small notice" style={{ marginTop: 6 }}>
                  البيانات الحالية: {p.original.name} · <span className="ltr">{p.original.phoneDisplay}</span> · {p.original.category} ·{" "}
                  {p.original.area} · {p.original.hours}
                </div>
              )}
              {(p.submitterName || p.submitterPhoneDisplay) && (
                <div className="small muted">
                  مقدّم من: {p.submitterName} <span className="ltr">{p.submitterPhoneDisplay}</span>
                </div>
              )}
            </div>
            <div className="inline-form">
              <Act intent="approvePlace" id={p.id} label={p.isCorrection ? "اعتماد التعديل" : "موافقة ونشر"} className="btn btn-primary btn-sm" />
              {p.submitterWhatsAppLink && (
                <a className="btn btn-wa btn-sm" href={p.submitterWhatsAppLink} target="_blank" rel="noopener">
                  <Icon name="whatsapp" size={18} /> تواصل
                </a>
              )}
              <RejectForm intent="rejectPlace" id={p.id} />
            </div>
          </div>
        ))}
      </section>

      {q.propertiesEnabled && (
        <section className="card" aria-labelledby="q-exp">
          <div className="pad stack" style={{ gap: 4 }}>
            <h2 id="q-exp">إعلانات هتخلص خلال 3 أيام ({q.expiring.length})</h2>
            <p className="muted small">ابعت تذكير للمعلن يجدد أو يقولك إنه اتباع.</p>
          </div>
          {q.expiring.length === 0 && <div className="empty">مفيش حاجة.</div>}
          {q.expiring.map((p) => (
            <div className="queue-item" key={p.id}>
              <div>
                <b>{p.title}</b> — {p.priceText} <span className="muted small">
                  · بينتهي {p.expiresText}
                  {p.autoDelete ? " (هيتحذف تلقائيًا)" : ""}
                </span>
              </div>
              <div className="inline-form">
                {p.whatsAppLink && (
                  <a className="btn btn-wa btn-sm" href={p.whatsAppLink} target="_blank" rel="noopener">
                    <Icon name="whatsapp" size={18} /> ابعت تذكير
                  </a>
                )}
                <ActDays intent="renewProperty" id={p.id} label="تجديد" placeholder={q.defaultDays} />
                <Act intent="closeProperty" id={p.id} label={p.closedText} />
              </div>
            </div>
          ))}
        </section>
      )}

      <section className="card" aria-labelledby="q-rep">
        <div className="pad">
          <h2 id="q-rep">بلاغات الزوار ({q.reports.length})</h2>
        </div>
        {q.reports.length === 0 && <div className="empty">مفيش بلاغات.</div>}
        {q.reports.map((r) => (
          <div className="queue-item" key={r.id}>
            <div>
              {r.isRemoval && <span className="badge badge-closed">طلب حذف رقم</span>}{" "}
              {r.placeName != null && (
                <>
                  <b>{r.placeName}</b> <span className="muted small ltr">{r.placePhoneDisplay}</span>
                </>
              )}
              {r.propertyTitle != null && <b>{r.propertyTitle}</b>} <span className="muted small">· {r.ago}</span>
              <div>{r.message}</div>
            </div>
            <div className="inline-form">
              {r.isRemoval && r.placeId != null && (
                <Act intent="hidePlace" id={r.id} label="إخفاء المكان وإغلاق الطلب" className="btn btn-danger btn-sm" confirm="تخفي المكان ده من الموقع وتقفل الطلب؟" />
              )}
              <Act intent="resolveReport" id={r.id} label="تم الحل" />
            </div>
          </div>
        ))}
      </section>

      {q.topCategories.length > 0 && (
        <section className="card pad stack">
          <h2>أكبر التصنيفات في الدليل</h2>
          <table className="list">
            <tbody>
              {q.topCategories.map((c) => (
                <tr key={c.name}>
                  <td>{c.name}</td>
                  <td>{c.count}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </section>
      )}
    </div>
  );
}
