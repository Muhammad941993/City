// /places/add — suggest a new place, or (?editOf=ID) a correction to an existing one (port of Places/Add.cshtml).
// Photos are only asked for while the "images" feature is on. The API validates and saves; this page shows its messages.
import { Form, Link, useNavigation } from "react-router";
import type { Route } from "./+types/places-add";
import type { RouteHandle } from "~/root";
import { FormError, ImagePicker } from "~/components/FormParts";
import { PlaceFields } from "~/components/PlaceFields";
import { Icon } from "~/components/Icon";
import { Turnstile } from "~/components/Turnstile";
import { apiGet } from "~/lib/api";
import { submitMultipart } from "~/lib/forms";
import { pageMeta } from "~/lib/meta";
import type { PlaceFormData, PlaceFormOptions } from "~/lib/types";

export const handle: RouteHandle = { nav: "add" };

export async function clientLoader({ request }: Route.LoaderArgs) {
  const editOf = new URL(request.url).searchParams.get("editOf");
  const valid = editOf && /^\d{1,9}$/.test(editOf) ? editOf : null;
  const [options, current] = await Promise.all([
    apiGet<PlaceFormOptions>(request, "/api/v1/forms/place"),
    valid ? apiGet<PlaceFormData>(request, `/api/v1/places/${valid}/form`) : Promise.resolve(null),
  ]);
  return { options, current, editOf: valid };
}

export async function clientAction({ request }: Route.ActionArgs) {
  const form = await request.formData();
  return submitMultipart(request, "/api/v1/places", form, "/submitted?kind=place");
}

export function meta({ matches, location, loaderData }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({ ...root, location, title: loaderData?.editOf ? "اقترح تعديل" : "أضف محل أو خدمة", noIndex: true });
}

export default function PlacesAdd({ loaderData, actionData, matches }: Route.ComponentProps) {
  const { options, current: c, editOf } = loaderData;
  const site = matches[0].loaderData.site;
  const busy = useNavigation().state === "submitting";
  const errors = actionData?.fields;
  const title = editOf ? "اقترح تعديل" : "أضف محل أو خدمة";

  return (
    <div className="page narrow" style={{ margin: "0 auto" }}>
      <div className="row">
        <Link className="icon-btn" to={editOf ? `/places/${editOf}` : "/add"} aria-label="رجوع">
          <Icon name="back" size={22} stroke={2.4} />
        </Link>
        <h1>{title}</h1>
      </div>
      <p className="muted">
        {editOf
          ? "عدّل البيانات اللي محتاجة تصحيح، وهنراجعها قبل ما تتغير على الموقع."
          : "الإضافة مجانية. هنراجع البيانات ونتواصل معاك قبل ما تظهر على الموقع."}
      </p>

      <Form method="post" encType="multipart/form-data" className="card pad stack">
        <FormError message={actionData?.error} />
        {editOf && <input type="hidden" name="editOf" value={editOf} />}

        <PlaceFields
          options={options}
          c={c}
          errors={errors}
          extra={
            options.imagesEnabled ? (
              <label className="field">
                <ImagePicker
                  name="images"
                  max={options.maxImages}
                  maxMegabytes={options.maxImageMegabytes}
                  error={errors?.images}
                  label={
                    <>
                      صور <span className="hint">(اختياري — لحد {options.maxImages} صور)</span>
                    </>
                  }
                />
              </label>
            ) : null
          }
        />

        <p className="muted small">
          الرقم اللي بتكتبه هيظهر للناس بعد النشر. ضيف رقمك إنت أو رقم حد وافق، وصاحب أي رقم يقدر يطلب حذفه في أي وقت (
          <Link to="/policy">سياسة النشر</Link>).
        </p>
        <Turnstile siteKey={site.turnstileSiteKey} resetOn={actionData} />
        <button className="btn btn-primary btn-block" type="submit" disabled={busy}>
          {busy ? "بيتبعت…" : "ابعت للمراجعة"}
        </button>
      </Form>
    </div>
  );
}
