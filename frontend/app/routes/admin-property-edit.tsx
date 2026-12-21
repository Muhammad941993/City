// /admin/properties/edit/:id? — create (no id) or manage one listing: fields, photos, status, badges, delete
// (port of Admin/Properties/Edit.cshtml).
import { useState } from "react";
import { Form, data, redirect, useNavigation, useSearchParams } from "react-router";
import type { Route } from "./+types/admin-property-edit";
import { ActionButton, RejectBox, SavedImages } from "~/components/AdminParts";
import { AdminNav } from "~/components/AdminNav";
import { FormError, ImagePicker } from "~/components/FormParts";
import { PropertyContactFields, PropertyDetailsFields } from "~/components/PropertyFields";
import { adminCall, apiGet } from "~/lib/api";
import { copyForm, type FormErrors } from "~/lib/forms";
import { pageMeta } from "~/lib/meta";
import type { AdminPropertyDetail, PropertyFormOptions, SavedId } from "~/lib/types";

const idOf = (v: string | undefined) => (v && /^\d{1,9}$/.test(v) ? v : null);

export async function clientLoader({ request, params }: Route.LoaderArgs) {
  const id = idOf(params.id);
  if (params.id && !id) throw data("Not Found", { status: 404 });
  const [options, detail] = await Promise.all([
    apiGet<PropertyFormOptions>(request, "/api/v1/forms/property"),
    id ? adminCall<AdminPropertyDetail>(request, "GET", `/api/v1/admin/properties/${id}`) : Promise.resolve(null),
  ]);
  return { options, detail: detail?.data ?? null };
}

export async function clientAction({ request, params }: Route.ActionArgs) {
  const id = idOf(params.id);
  const form = await request.formData();
  const intent = String(form.get("intent") ?? "save");
  const here = id ? `/admin/properties/edit/${id}` : "/admin/properties/edit";

  if (intent === "save" || intent === "publish") {
    form.delete("intent");
    if (intent === "publish") form.set("publish", "true");
    const res = await adminCall<SavedId & FormErrors>(request, "POST", id ? `/api/v1/admin/properties/${id}` : "/api/v1/admin/properties", copyForm(form), { allowMissing: true });
    if (res.status === 200 && res.data) return redirect(`/admin/properties/edit/${res.data.id}?saved=true`);
    if (res.status === 404) throw data("Not Found", { status: 404 });
    return data<FormErrors>(res.data ?? { error: "حصلت مشكلة، جرّب تاني." }, { status: 400 });
  }
  if (!id) throw data("Bad Request", { status: 400 });

  const base = `/api/v1/admin/properties/${id}`;
  switch (intent) {
    case "approve": {
      const days = Number.parseInt(String(form.get("days") ?? ""), 10);
      await adminCall(request, "POST", `${base}/approve`, Number.isFinite(days) ? { days } : undefined);
      return redirect(`${here}?saved=published`);
    }
    case "reject":
      await adminCall(request, "POST", `${base}/reject`, { reason: String(form.get("reason") ?? "").slice(0, 300) });
      return redirect(`${here}?saved=rejected`);
    case "close":
      await adminCall(request, "POST", `${base}/close`);
      return redirect(`${here}?saved=closed`);
    case "toggle": {
      const flag = String(form.get("flag") ?? "");
      if (flag !== "verified" && flag !== "featured") throw data("Bad Request", { status: 400 });
      await adminCall(request, "POST", `${base}/toggle/${flag}`);
      return redirect(here);
    }
    case "deleteImage": {
      const imageId = idOf(String(form.get("imageId") ?? ""));
      if (!imageId) throw data("Bad Request", { status: 400 });
      await adminCall(request, "POST", `${base}/images/${imageId}/delete`);
      return redirect(here);
    }
    case "delete":
      await adminCall(request, "POST", `${base}/delete`);
      return redirect("/admin/properties");
    default:
      throw data("Bad Request", { status: 400 });
  }
}

export function meta({ matches, location, loaderData }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({ ...root, location, title: loaderData?.detail ? `عقار #${loaderData.detail.id}` : "إضافة عقار", noIndex: true });
}

const FLASH: Record<string, string> = {
  true: "تم الحفظ.",
  published: "تم النشر.",
  rejected: "تم الرفض.",
  closed: "تم التعليم كمباع / مؤجر.",
};

export default function AdminPropertyEdit({ loaderData: { options, detail: p }, actionData }: Route.ComponentProps) {
  const [params] = useSearchParams();
  const flash = FLASH[params.get("saved") ?? ""];
  const busy = useNavigation().state === "submitting";
  const errors = actionData?.fields;
  const [type, setType] = useState(p?.form.type ?? "");
  const [kind, setKind] = useState(p?.form.kind ?? "Offer");

  return (
    <div className="page">
      <AdminNav current="properties" />
      {flash && (
        <div className="notice notice-ok" role="status">
          {flash}
        </div>
      )}

      <div className="two-col">
        <Form method="post" encType="multipart/form-data" className="card pad stack" key={p ? `${p.id}-${p.status}-${p.images.length}-${flash ?? ""}` : "new"}>
          <h1>{p ? `عقار #${p.id}` : "إضافة عقار"}</h1>
          <FormError message={actionData?.error} />
          <PropertyDetailsFields areas={options.areas} d={p?.form} errors={errors} type={type} onType={setType} kind={kind} onKind={setKind} />
          <PropertyContactFields d={p?.form} errors={errors} kind={kind} />
          <label className="field">
            <ImagePicker name="images" max={options.maxImages} maxMegabytes={options.maxImageMegabytes} error={errors?.images} label="إضافة صور" />
          </label>
          <fieldset className="stack" style={{ border: 0, padding: 0, margin: 0 }}>
            <label className="field">
              عدد أيام النشر من النهاردة
              <span className="hint">
                {" "}
                (سيبه فاضي = {p ? "من غير تغيير" : `الافتراضي ${options.defaultDays} يوم`}؛ بيتحسب من لحظة الحفظ)
              </span>
              <input className="input ltr" name="days" type="number" inputMode="numeric" min={1} max={365} placeholder={String(options.defaultDays)} style={{ maxWidth: 160 }} />
            </label>
            <label className="field">
              الحذف التلقائي لما المدة تخلص
              <select className="input" name="autoDelete" defaultValue={p && !p.autoDelete ? "false" : "true"} style={{ maxWidth: 280 }}>
                <option value="true">شغّال: يتحذف الإعلان وصوره نهائيًا</option>
                <option value="false">متوقف: يتعلّم «منتهي» بس</option>
              </select>
            </label>
          </fieldset>
          <div className="actions">
            <button className="btn btn-primary" type="submit" name="intent" value="save" disabled={busy}>
              حفظ
            </button>
            {(!p || p.status !== "Published") && (
              <button className="btn" type="submit" name="intent" value="publish" disabled={busy}>
                حفظ ونشر
              </button>
            )}
          </div>
        </Form>

        {p && (
          <aside className="stack">
            <section className="card pad stack">
              <div>
                <b>الحالة:</b> {p.statusText}
              </div>
              {p.rejectionReason && <div className="small muted">سبب الرفض: {p.rejectionReason}</div>}
              {p.publishedText && <div className="small">نُشر: {p.publishedText}</div>}
              {p.expiresText && (
                <div className="small">
                  ينتهي: {p.expiresText} · {p.autoDelete ? "هيتحذف تلقائيًا بعدها" : "مش هيتحذف تلقائيًا"}
                </div>
              )}
              {p.isPubliclyVisible && (
                <a className="small" href={`/properties/${p.id}`} target="_blank" rel="noopener">
                  شوف الإعلان على الموقع
                </a>
              )}
              <Form method="post" className="inline-form" preventScrollReset>
                <input type="hidden" name="intent" value="approve" />
                <label className="sr-only" htmlFor="approveDays">
                  عدد الأيام
                </label>
                <input className="input ltr" id="approveDays" name="days" type="number" inputMode="numeric" min={1} max={365} placeholder={`${p.defaultDays} يوم`} style={{ flex: "0 1 110px" }} />
                <button className="btn btn-primary btn-sm">{p.status === "Published" ? "تجديد" : "موافقة ونشر"}</button>
              </Form>
              {p.status === "Published" && <ActionButton intent="close" label={p.closedText} className="btn btn-block" />}
              <RejectBox />
              <div className="actions">
                <ActionButton intent="toggle" extra={{ flag: "verified" }} label={p.isVerified ? "شيل علامة موثّق" : "علامة موثّق"} />
                <ActionButton intent="toggle" extra={{ flag: "featured" }} label={p.isFeatured ? "شيل مميز" : "اجعله مميز"} />
              </div>
            </section>
            <SavedImages images={p.images} />
            <ActionButton intent="delete" label="حذف الإعلان نهائياً" className="btn btn-danger btn-block" confirm="حذف الإعلان نهائياً؟" />
          </aside>
        )}
      </div>
    </div>
  );
}
