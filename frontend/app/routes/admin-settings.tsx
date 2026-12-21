// /admin/settings — city name, site WhatsApp number, property photo limit and days, and feature switches (port of Admin/Settings.cshtml).
import { Form, data, useActionData } from "react-router";
import type { Route } from "./+types/admin-settings";
import { AdminNav } from "~/components/AdminNav";
import { adminCall } from "~/lib/api";
import { pageMeta } from "~/lib/meta";
import type { ActionMessage, AdminSettings } from "~/lib/types";

export async function clientLoader({ request }: Route.LoaderArgs) {
  const res = await adminCall<AdminSettings>(request, "GET", "/api/v1/admin/settings");
  return res.data!;
}

export async function clientAction({ request }: Route.ActionArgs) {
  const form = await request.formData();
  const intent = String(form.get("intent") ?? "");
  const base = "/api/v1/admin/settings";
  let res;
  const VALUE_PATHS: Record<string, string> = {
    city: "city",
    whatsapp: "whatsapp",
    photos: "max-property-photos",
    days: "default-property-days",
  };
  if (VALUE_PATHS[intent]) {
    res = await adminCall<ActionMessage>(request, "POST", `${base}/${VALUE_PATHS[intent]}`, { value: String(form.get("value") ?? "").slice(0, 100) });
  } else if (intent === "feature") {
    const key = String(form.get("key") ?? "");
    if (!/^[a-z]{1,30}$/.test(key)) throw data("Bad Request", { status: 400 });
    res = await adminCall<ActionMessage>(request, "POST", `${base}/features/${key}`, { enabled: form.get("enabled") === "true" });
  } else {
    throw data("Bad Request", { status: 400 });
  }
  return { message: res.data?.message ?? "", ok: res.status < 400 };
}

export function meta({ matches, location }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({ ...root, location, title: "الإعدادات", noIndex: true });
}

export default function AdminSettingsPage({ loaderData: d }: Route.ComponentProps) {
  const result = useActionData<typeof clientAction>();
  return (
    <div className="page">
      <AdminNav current="settings" />
      {result?.message && (
        <div className={`notice ${result.ok ? "notice-ok" : "notice-err"}`} role={result.ok ? "status" : "alert"}>
          {result.message}
        </div>
      )}

      <section className="card pad stack">
        <h2>اسم المدينة</h2>
        <p className="muted small">بيظهر في عنوان الموقع وفي كل الصفحات («دليل …»). التغيير بيشتغل فورًا.</p>
        <Form method="post" className="inline-form" preventScrollReset>
          <input type="hidden" name="intent" value="city" />
          <label className="sr-only" htmlFor="cityName">
            اسم المدينة
          </label>
          <input className="input" id="cityName" name="value" defaultValue={d.cityName} maxLength={d.cityNameMaxLength} required style={{ flex: "1 1 220px" }} />
          <button className="btn btn-primary btn-sm">حفظ</button>
        </Form>
      </section>

      <section className="card pad stack">
        <h2>رقم واتساب الموقع</h2>
        <p className="muted small">بيظهر في صفحة «تواصل معنا». سيبه فاضي لو مش عايز تعرض وسيلة تواصل (القسم بيختفي).</p>
        <Form method="post" className="inline-form" preventScrollReset>
          <input type="hidden" name="intent" value="whatsapp" />
          <label className="sr-only" htmlFor="whatsApp">
            رقم واتساب
          </label>
          <input className="input ltr" id="whatsApp" name="value" type="tel" inputMode="tel" defaultValue={d.whatsApp} placeholder="01012345678" style={{ flex: "1 1 220px" }} />
          <button className="btn btn-primary btn-sm">حفظ</button>
        </Form>
      </section>

      <section className="card pad stack">
        <h2>العقارات</h2>
        <p className="muted small">
          أقصى عدد صور للعقار الواحد (من 1 لـ {d.maxPropertyPhotosLimit}). بيتطبق على الإعلانات الجديدة وعلى الإضافة من لوحة التحكم.
        </p>
        <Form method="post" className="inline-form" preventScrollReset>
          <input type="hidden" name="intent" value="photos" />
          <label className="sr-only" htmlFor="maxPhotos">
            أقصى عدد صور للعقار
          </label>
          <input className="input ltr" id="maxPhotos" name="value" type="number" inputMode="numeric" min={1} max={d.maxPropertyPhotosLimit} defaultValue={d.maxPropertyPhotos} required style={{ flex: "0 1 120px" }} />
          <button className="btn btn-primary btn-sm">حفظ</button>
        </Form>
        <p className="muted small">
          عدد الأيام اللي العقار بيفضل منشور فيها لما توافق عليه من غير ما تكتب رقم (من {d.minDays} لـ {d.maxDays}). بعد ما المدة تخلص، العقار وصوره
          بيتحذفوا نهائيًا لو «الحذف التلقائي» شغّال عليه (الافتراضي).
        </p>
        <Form method="post" className="inline-form" preventScrollReset>
          <input type="hidden" name="intent" value="days" />
          <label className="sr-only" htmlFor="defaultDays">
            عدد أيام النشر الافتراضي
          </label>
          <input className="input ltr" id="defaultDays" name="value" type="number" inputMode="numeric" min={d.minDays} max={d.maxDays} defaultValue={d.defaultPropertyDays} required style={{ flex: "0 1 120px" }} />
          <button className="btn btn-primary btn-sm">حفظ</button>
        </Form>
      </section>

      <section className="card pad stack">
        <h2>مميزات الموقع</h2>
        <p className="muted small">أي ميزة موقوفة بتختفي من الموقع كله وصفحاتها بترجع «غير موجودة». التغيير بيشتغل فورًا.</p>
        {d.features.map((f) => (
          <Form key={f.key} method="post" className="inline-form" style={{ borderTop: "1px solid var(--line)", paddingTop: 12 }} preventScrollReset>
            <input type="hidden" name="intent" value="feature" />
            <input type="hidden" name="key" value={f.key} />
            <input type="hidden" name="enabled" value={f.enabled ? "false" : "true"} />
            <div style={{ flex: "1 1 260px" }}>
              <b>{f.title}</b> <span className={`badge ${f.enabled ? "badge-owner" : "badge-broker"}`}>{f.enabled ? "شغّالة" : "موقوفة"}</span>
              <div className="muted small">{f.description}</div>
            </div>
            <button className={`btn ${f.enabled ? "btn-danger" : "btn-primary"} btn-sm`}>{f.enabled ? "إيقاف" : "تشغيل"}</button>
          </Form>
        ))}
      </section>
    </div>
  );
}
