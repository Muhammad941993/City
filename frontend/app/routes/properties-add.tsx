// /properties/add — add a listing in three steps: details, photos, contact (port of Properties/Add.cshtml).
// All steps are in one form, so everything is sent together; the steps only show one part at a time.
import { useRef, useState } from "react";
import { Form, Link, useNavigation } from "react-router";
import type { Route } from "./+types/properties-add";
import type { RouteHandle } from "~/root";
import { FieldError, FormError, ImagePicker } from "~/components/FormParts";
import { Icon } from "~/components/Icon";
import { PropertyContactFields, PropertyDetailsFields } from "~/components/PropertyFields";
import { Turnstile } from "~/components/Turnstile";
import { apiGet } from "~/lib/api";
import { submitMultipart } from "~/lib/forms";
import { pageMeta } from "~/lib/meta";
import type { PropertyFormOptions } from "~/lib/types";

export const handle: RouteHandle = { nav: "add" };

export async function clientLoader({ request }: Route.LoaderArgs) {
  return apiGet<PropertyFormOptions>(request, "/api/v1/forms/property");
}

export async function clientAction({ request }: Route.ActionArgs) {
  const form = await request.formData();
  return submitMultipart(request, "/api/v1/properties", form, "/submitted?kind=property");
}

export function meta({ matches, location }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({ ...root, location, title: "أضف عقارك", noIndex: true });
}

/** Which step each field belongs to, to jump to the first step with a problem after the API refuses the form. */
const STEP_OF: Record<string, number> = { images: 1, advertiserName: 2, advertiserPhone: 2, advertiserType: 2, mapUrl: 2 };
const STEPS = 3;

export default function PropertiesAdd({ loaderData: options, actionData, matches }: Route.ComponentProps) {
  const site = matches[0].loaderData.site;
  const busy = useNavigation().state === "submitting";
  const errors = actionData?.fields;
  const form = useRef<HTMLFormElement>(null);
  const [type, setType] = useState("");
  const [kind, setKind] = useState("Offer");
  const [step, setStep] = useState(0);
  const [seenErrors, setSeenErrors] = useState(errors);

  // A new refusal from the API: go to the first step that has a message.
  if (errors !== seenErrors) {
    setSeenErrors(errors);
    if (errors) setStep(Math.min(...Object.keys(errors).map((k) => STEP_OF[k] ?? 0)));
  }

  /** The browser's own checks (required, number ranges) for the visible step before moving on. */
  function next() {
    const fields = form.current?.querySelectorAll<HTMLElement>(`[data-step="${step}"] input, [data-step="${step}"] select, [data-step="${step}"] textarea`);
    for (const el of Array.from(fields ?? [])) {
      const f = el as HTMLInputElement;
      if (f.offsetParent !== null && !f.checkValidity()) return f.reportValidity();
    }
    setStep(step + 1);
  }

  return (
    <div className="page narrow" style={{ margin: "0 auto" }}>
      <div className="row">
        <Link className="icon-btn" to="/add" aria-label="إغلاق">
          <Icon name="close" size={22} stroke={2.4} />
        </Link>
        <h1>أضف عقارك</h1>
      </div>

      <Form method="post" encType="multipart/form-data" className="card pad stack" ref={form} noValidate>
        <div className="stack">
          <div className="muted small">
            الخطوة {step + 1} من {STEPS}
          </div>
          <div className="progress">
            <div style={{ width: `${((step + 1) / STEPS) * 100}%` }} />
          </div>
        </div>
        <FormError message={actionData?.error} />

        <section className="step stack" data-step="0" aria-label="بيانات العقار" hidden={step !== 0}>
          <PropertyDetailsFields areas={options.areas} errors={errors} type={type} onType={setType} kind={kind} onKind={setKind} />
        </section>

        <section className="step stack" data-step="1" aria-label="الصور" hidden={step !== 1}>
          <h2>صور العقار</h2>
          <p className="muted small">
            {kind === "Wanted"
              ? `الصور اختيارية: لو عندك صورة تشبه اللي بتدوّر عليه ضيفها (لحد ${options.maxImages} صور).`
              : `من 1 لـ ${options.maxImages} صور. الصور الواضحة بتجيب اتصالات أكتر.`}
          </p>
          <ImagePicker
            name="images"
            max={options.maxImages}
            required={kind !== "Wanted"}
            error={errors?.images}
            label={<span className="btn btn-block">{kind === "Wanted" ? "اختار صور (اختياري)" : "اختار صور العقار"}</span>}
          />
        </section>

        <section className="step stack" data-step="2" aria-label="بيانات التواصل" hidden={step !== 2}>
          <PropertyContactFields errors={errors} kind={kind} />
          <div className="notice">رقمك مش هيظهر للناس غير بعد ما نراجع {kind === "Wanted" ? "طلبك" : "إعلانك"}.</div>
          <Turnstile siteKey={site.turnstileSiteKey} resetOn={actionData} />
        </section>

        <div className="actions">
          {step > 0 && (
            <button className="btn" type="button" onClick={() => setStep(step - 1)}>
              رجوع
            </button>
          )}
          {step < STEPS - 1 ? (
            <button className="btn btn-primary" type="button" onClick={next}>
              التالي
            </button>
          ) : (
            <button className="btn btn-primary" type="submit" disabled={busy}>
              {busy ? "بيتبعت…" : "ابعت الإعلان"}
            </button>
          )}
        </div>
      </Form>

      {site.whatsAppLink && (
        <p className="muted small" style={{ textAlign: "center" }}>
          صعب عليك الفورم؟{" "}
          <a href={site.whatsAppLink} target="_blank" rel="noopener">
            ابعتلنا البيانات والصور على واتساب
          </a>
        </p>
      )}
    </div>
  );
}
