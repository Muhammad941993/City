// /admin/import — bulk import of places from a CSV file: preview first, save only on confirm (port of Admin/Import.cshtml).
// The file goes from the browser to the API as a multipart form; the API keeps it for 30 minutes under a token until confirmed.
import { useState } from "react";
import { Form, data, useActionData, useNavigation } from "react-router";
import type { Route } from "./+types/admin-import";
import { AdminNav } from "~/components/AdminNav";
import { adminCall } from "~/lib/api";
import { pageMeta } from "~/lib/meta";
import type { ActionMessage, AdminImportInfo, AdminImportPreview, ImportTemplate } from "~/lib/types";

/** The CSV template comes from the API as JSON (the sign-in cookie is needed), so the page saves it as a file itself. */
function TemplateLink() {
  const [failed, setFailed] = useState(false);
  async function download() {
    setFailed(false);
    try {
      const res = await adminCall<ImportTemplate>(new Request(window.location.href), "GET", "/api/v1/admin/import/template");
      if (!res.data) throw new Error("empty");
      const url = URL.createObjectURL(new Blob([res.data.content], { type: "text/csv;charset=utf-8" }));
      const a = Object.assign(document.createElement("a"), { href: url, download: res.data.fileName });
      a.click();
      URL.revokeObjectURL(url);
    } catch {
      setFailed(true);
    }
  }
  return (
    <>
      <button type="button" className="link-btn" onClick={download}>
        النموذج
      </button>
      {failed && <span className="error" role="alert"> (حصلت مشكلة، جرّب تاني)</span>}
    </>
  );
}

export async function clientLoader({ request }: Route.LoaderArgs) {
  const res = await adminCall<AdminImportInfo>(request, "GET", "/api/v1/admin/import");
  return res.data!;
}

export async function clientAction({ request }: Route.ActionArgs) {
  const form = await request.formData();
  const intent = String(form.get("intent") ?? "");
  const base = "/api/v1/admin/import";

  if (intent === "preview") {
    const file = form.get("file");
    if (!(file instanceof File) || file.size === 0) return { kind: "error" as const, message: "اختار ملف CSV الأول." };
    const body = new FormData();
    body.set("file", file, "places.csv");
    const res = await adminCall<AdminImportPreview & ActionMessage>(request, "POST", `${base}/preview`, body);
    if (res.status >= 400) return { kind: "error" as const, message: res.data?.message ?? "حصلت مشكلة." };
    return { kind: "preview" as const, preview: res.data! };
  }
  if (intent === "confirm") {
    const res = await adminCall<ActionMessage>(request, "POST", `${base}/confirm`, { token: String(form.get("token") ?? "").slice(0, 64) });
    return { kind: res.status < 400 ? ("done" as const) : ("error" as const), message: res.data?.message ?? "" };
  }
  if (intent === "undo") {
    const batch = String(form.get("batchId") ?? "");
    if (!/^[0-9a-f-]{36}$/i.test(batch)) throw data("Bad Request", { status: 400 });
    const res = await adminCall<ActionMessage>(request, "POST", `${base}/undo/${batch}`, undefined, { allowMissing: true });
    return { kind: res.status < 400 ? ("done" as const) : ("error" as const), message: res.data?.message ?? "" };
  }
  throw data("Bad Request", { status: 400 });
}

export function meta({ matches, location }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({ ...root, location, title: "استيراد أماكن", noIndex: true });
}

function IssueTable({ rows }: { rows: { line: number; name: string; reason: string }[] }) {
  return (
    <div className="card table-wrap">
      <table className="list">
        <thead>
          <tr>
            <th>صف</th>
            <th>الاسم</th>
            <th>السبب</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((e, i) => (
            <tr key={`${e.line}-${i}`}>
              <td>{e.line}</td>
              <td>{e.name}</td>
              <td>{e.reason}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

export default function AdminImport({ loaderData: d }: Route.ComponentProps) {
  const result = useActionData<typeof clientAction>();
  const busy = useNavigation().state !== "idle";
  const p = result?.kind === "preview" ? result.preview : null;
  const message = result && result.kind !== "preview" ? result : null;

  return (
    <div className="page">
      <AdminNav current="import" />
      {message?.message && (
        <div className={`notice ${message.kind === "done" ? "notice-ok" : "notice-err"}`} role={message.kind === "done" ? "status" : "alert"}>
          {message.message}
        </div>
      )}

      {p && (
        <section className="card pad stack">
          <h2>معاينة الملف</h2>
          {p.fileError ? (
            <div className="notice notice-err" role="alert">
              {p.fileError}
            </div>
          ) : (
            <>
              <p>
                <b>{p.validCount}</b> صف سليم · <b>{p.errorCount}</b> فيه مشكلة · <b>{p.duplicateCount}</b> مكرر{" "}
                <span className="muted small">(لسه مفيش حاجة اتحفظت)</span>
              </p>
              {p.warningCount > 0 && (
                <details>
                  <summary>{p.warningCount} تنبيه: نفس الرقم لمكان تاني (هيتضافوا برضه)</summary>
                  <IssueTable rows={p.warnings} />
                </details>
              )}
              {p.issues.length > 0 && <IssueTable rows={p.issues} />}
              {p.errorCount + p.duplicateCount > p.issues.length && <p className="muted small">بيظهر أول 200 صف بس.</p>}
              {p.token ? (
                <Form method="post" className="inline-form">
                  <input type="hidden" name="intent" value="confirm" />
                  <input type="hidden" name="token" value={p.token} />
                  <button className="btn btn-primary" disabled={busy}>
                    إضافة الـ {p.validCount} مكان السليمين
                  </button>
                  <span className="muted small">هيتنشروا فورًا وبدون علامة «موثّق» إلا لو العمود verified = yes.</span>
                </Form>
              ) : (
                <div className="notice notice-err">مفيش صفوف سليمة للإضافة.</div>
              )}
            </>
          )}
        </section>
      )}

      <section className="card pad stack">
        <h2>رفع ملف جديد</h2>
        <ol className="muted small">
          <li>
            نزّل <TemplateLink /> واملاه في Excel.
          </li>
          <li>احفظه بصيغة «CSV UTF-8».</li>
          <li>
            ارفعه هنا. لحد {d.maxRows} صف و{d.maxMegabytes} ميجا، وهتشوف معاينة قبل ما أي حاجة تتحفظ.
          </li>
        </ol>
        <Form method="post" encType="multipart/form-data" className="inline-form">
          <input type="hidden" name="intent" value="preview" />
          <label className="sr-only" htmlFor="file">
            ملف CSV
          </label>
          <input className="input" id="file" name="file" type="file" accept=".csv,text/csv" required style={{ flex: "1 1 260px" }} />
          <button className="btn btn-primary btn-sm" disabled={busy}>
            معاينة
          </button>
        </Form>
      </section>

      <section className="card pad stack">
        <h2>التصنيفات والمناطق المسموحة</h2>
        <p className="muted small">
          الأسماء لازم تطابق دي (من غير اهتمام بالمسافات والتشكيل وأ/إ/آ وى/ي). الاسم الغلط بيخلي الصف يتخطى، ومفيش تصنيف بيتعمل بالغلط.
        </p>
        <b>التصنيفات (الفرعي بين قوسين)</b>
        <ul>
          {d.categories.map((c) => (
            <li key={c.name}>
              {c.name}
              {c.children.length > 0 && <span className="muted small"> ({c.children.join("، ")})</span>}
            </li>
          ))}
        </ul>
        <b>المناطق</b>
        <p>{d.areas.join("، ")}</p>
      </section>

      {d.batches.length > 0 && (
        <section className="card pad stack">
          <h2>آخر عمليات الاستيراد</h2>
          {d.batches.map((b) => (
            <Form
              key={b.batchId}
              method="post"
              className="inline-form"
              style={{ borderTop: "1px solid var(--line)", paddingTop: 12 }}
              onSubmit={(e) => !window.confirm(`تحذف الـ ${b.count} مكان بتوع الاستيراد ده؟`) && e.preventDefault()}
            >
              <input type="hidden" name="intent" value="undo" />
              <input type="hidden" name="batchId" value={b.batchId} />
              <div style={{ flex: "1 1 260px" }}>
                <b>{b.count} مكان</b> <span className="muted small">· {b.dateText}</span>
              </div>
              <button className="btn btn-danger btn-sm">تراجع عن الاستيراد</button>
            </Form>
          ))}
        </section>
      )}
    </div>
  );
}
