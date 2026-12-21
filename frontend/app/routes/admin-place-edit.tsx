// /admin/places/edit/:id? — create (no id) or manage one place: fields, photos, status, verified badge, delete
// (port of Admin/Places/Edit.cshtml). Places the admin adds are published at once.
import { Form, Link, data, redirect, useNavigation, useSearchParams } from "react-router";
import type { Route } from "./+types/admin-place-edit";
import { ActionButton, RejectBox, SavedImages } from "~/components/AdminParts";
import { AdminNav } from "~/components/AdminNav";
import { FormError, ImagePicker } from "~/components/FormParts";
import { PlaceFields } from "~/components/PlaceFields";
import { adminCall, apiGet } from "~/lib/api";
import { copyForm, type FormErrors } from "~/lib/forms";
import { pageMeta } from "~/lib/meta";
import type { AdminPlaceDetail, PlaceFormOptions, SavedId } from "~/lib/types";

const idOf = (v: string | undefined) => (v && /^\d{1,9}$/.test(v) ? v : null);

export async function clientLoader({ request, params }: Route.LoaderArgs) {
  const id = idOf(params.id);
  if (params.id && !id) throw data("Not Found", { status: 404 });
  const [options, detail] = await Promise.all([
    apiGet<PlaceFormOptions>(request, "/api/v1/forms/place"),
    id ? adminCall<AdminPlaceDetail>(request, "GET", `/api/v1/admin/places/${id}`) : Promise.resolve(null),
  ]);
  return { options, detail: detail?.data ?? null };
}

export async function clientAction({ request, params }: Route.ActionArgs) {
  const id = idOf(params.id);
  const form = await request.formData();
  const intent = String(form.get("intent") ?? "save");
  const here = id ? `/admin/places/edit/${id}` : "/admin/places/edit";

  if (intent === "save") {
    form.delete("intent");
    const res = await adminCall<SavedId & FormErrors>(request, "POST", id ? `/api/v1/admin/places/${id}` : "/api/v1/admin/places", copyForm(form), { allowMissing: true });
    if (res.status === 200 && res.data) return redirect(`/admin/places/edit/${res.data.id}?saved=true`);
    if (res.status === 404) throw data("Not Found", { status: 404 });
    return data<FormErrors>(res.data ?? { error: "حصلت مشكلة، جرّب تاني." }, { status: 400 });
  }
  if (!id) throw data("Bad Request", { status: 400 });

  switch (intent) {
    case "approve": {
      // A suggested correction is merged into the original place: go to that one.
      const res = await adminCall<SavedId>(request, "POST", `/api/v1/admin/places/${id}/approve`);
      return redirect(`/admin/places/edit/${res.data?.id ?? id}?saved=published`);
    }
    case "reject": {
      await adminCall(request, "POST", `/api/v1/admin/places/${id}/reject`, { reason: String(form.get("reason") ?? "").slice(0, 300) });
      return redirect(`${here}?saved=rejected`);
    }
    case "toggleVerified":
      await adminCall(request, "POST", `/api/v1/admin/places/${id}/toggle-verified`);
      return redirect(here);
    case "deleteImage": {
      const imageId = idOf(String(form.get("imageId") ?? ""));
      if (!imageId) throw data("Bad Request", { status: 400 });
      await adminCall(request, "POST", `/api/v1/admin/places/${id}/images/${imageId}/delete`);
      return redirect(here);
    }
    case "delete":
      await adminCall(request, "POST", `/api/v1/admin/places/${id}/delete`);
      return redirect("/admin/places?done=deleted");
    default:
      throw data("Bad Request", { status: 400 });
  }
}

export function meta({ matches, location, loaderData }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({ ...root, location, title: loaderData?.detail?.form.name ?? "إضافة مكان", noIndex: true });
}

const FLASH: Record<string, string> = { true: "تم الحفظ.", published: "تم النشر.", rejected: "تم الرفض." };

export default function AdminPlaceEdit({ loaderData: { options, detail: p }, actionData }: Route.ComponentProps) {
  const [params] = useSearchParams();
  const flash = FLASH[params.get("saved") ?? ""];
  const busy = useNavigation().state === "submitting";
  const errors = actionData?.fields;

  return (
    <div className="page">
      <AdminNav current="places" />
      {flash && (
        <div className="notice notice-ok" role="status">
          {flash}
        </div>
      )}
      {p?.editOfId != null && (
        <div className="notice">
          ده اقتراح تعديل على <Link to={`/admin/places/edit/${p.editOfId}`}>المكان الأصلي</Link>. اعتماده هينقل البيانات دي للمكان الأصلي.
        </div>
      )}

      <div className="two-col">
        {/* key: after saving, the fields start again from what the server now has */}
        <Form method="post" encType="multipart/form-data" className="card pad stack" key={p ? `${p.id}-${p.updatedText}-${p.images.length}` : "new"}>
          <h1>{p ? p.form.name : "إضافة مكان"}</h1>
          <FormError message={actionData?.error} />
          <PlaceFields options={options} c={p?.form} errors={errors} />
          {options.imagesEnabled && (
            <label className="field">
              <ImagePicker name="images" max={options.maxImages} maxMegabytes={options.maxImageMegabytes} error={errors?.images} label="إضافة صور" />
            </label>
          )}
          <button className="btn btn-primary" type="submit" name="intent" value="save" disabled={busy}>
            حفظ
          </button>
        </Form>

        {p && (
          <aside className="stack">
            <section className="card pad stack">
              <div>
                <b>الحالة:</b> {p.statusText}
              </div>
              {p.rejectionReason && <div className="small muted">سبب الرفض: {p.rejectionReason}</div>}
              <div className="small">آخر تحديث: {p.updatedText}</div>
              {p.status === "Published" && p.editOfId == null && (
                <a className="small" href={`/places/${p.id}`} target="_blank" rel="noopener">
                  شوف الصفحة على الموقع
                </a>
              )}
              {p.status !== "Published" && (
                <>
                  <ActionButton intent="approve" label={p.editOfId == null ? "موافقة ونشر" : "اعتماد التعديل"} className="btn btn-primary btn-block" />
                  <RejectBox />
                </>
              )}
              {p.editOfId == null && <ActionButton intent="toggleVerified" label={p.isVerified ? "شيل علامة موثّق" : "علامة موثّق"} className="btn btn-block" />}
            </section>
            {options.imagesEnabled && <SavedImages images={p.images} />}
            <ActionButton intent="delete" label="حذف نهائياً" className="btn btn-danger btn-block" confirm="حذف المكان نهائياً؟" />
          </aside>
        )}
      </div>
    </div>
  );
}
