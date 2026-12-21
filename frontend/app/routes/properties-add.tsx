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
import { isEgyptMobile, PHONE_MESSAGE } from "~/lib/phone";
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
  const apiErrors = actionData?.fields;
  const form = useRef<HTMLFormElement>(null);
  // Problems found in the browser before anything is sent; the API's own answer (if any) shows too.
  const [local, setLocal] = useState<Record<string, string>>({});
  const errors = { ...local, ...apiErrors };
  const [type, setType] = useState("");
  const [kind, setKind] = useState("Offer");
  const [step, setStep] = useState(0);
  const [seenErrors, setSeenErrors] = useState(apiErrors);

  // A new refusal from the API: go to the first step that has a message.
  if (apiErrors !== seenErrors) {
    setSeenErrors(apiErrors);
    setLocal({});
    if (apiErrors) setStep(Math.min(...Object.keys(apiErrors).map((k) => STEP_OF[k] ?? 0)));
  }

  /**
   * The first problem on one step, or null: the browser's own checks (required, number ranges) plus what it cannot see by
   * itself: a photo for an offer (a wanted listing may skip photos), a real name, and a valid mobile number (11 digits, the same rule as the API).
   * Returns where the problem is and the message; `field` is set when the browser can show its own bubble on it.
   */
  type Problem = { field?: HTMLInputElement; messages: Record<string, string> };
  function problemOn(s: number): Problem | null {
    const root = form.current?.querySelector<HTMLElement>(`[data-step="${s}"]`);
    if (!root) return null;
    const messages: Record<string, string> = {};
    let first: HTMLInputElement | undefined;
    for (const el of Array.from(root.querySelectorAll<HTMLInputElement>("input, select, textarea"))) {
      if (el.disabled || el.type === "file") continue;
      const hidden = el.closest("[hidden]"); // e.g. rooms and floor of a land plot (the step itself is not counted)
      if (hidden && hidden !== root) continue;
      // Name and phone are both reported at once; any other field is left to the browser's own bubble.
      if (el.name === "advertiserName" && el.value.trim() === "") {
        messages[el.name] = "اكتب اسمك";
        first ??= el;
      } else if (el.name === "advertiserPhone" && !isEgyptMobile(el.value)) {
        messages[el.name] = el.value.trim() === "" ? "اكتب رقم موبايلك" : PHONE_MESSAGE;
        first ??= el;
      } else if (!el.checkValidity() && Object.keys(messages).length === 0) {
        return { field: el, messages };
      }
    }
    const photos = root.querySelector<HTMLInputElement>('input[type="file"]');
    if (photos && kind !== "Wanted" && (photos.files?.length ?? 0) === 0) messages.images = "ضيف صورة واحدة على الأقل.";
    return Object.keys(messages).length > 0 ? { field: first, messages } : null;
  }

  /** Shows a problem: the message under its field and the browser's bubble when it has one. */
  function show(p: Problem) {
    setLocal(p.messages);
    if (Object.keys(p.messages).length === 0) p.field?.reportValidity();
    else p.field?.focus();
  }

  function next() {
    const p = problemOn(step);
    if (p) return show(p);
    setLocal({});
    setStep(step + 1);
  }

  /** Nothing is sent until every step is complete; Enter in an early step only moves on. */
  function onSubmit(e: React.FormEvent<HTMLFormElement>) {
    if (step < STEPS - 1) {
      e.preventDefault();
      return next();
    }
    for (let s = 0; s < STEPS; s++) {
      const p = problemOn(s);
      if (p) {
        e.preventDefault();
        setStep(s);
        // The step must be on screen before the browser can point at a field in it.
        return void setTimeout(() => show(p), 0);
      }
    }
  }

  return (
    <div className="page narrow" style={{ margin: "0 auto" }}>
      <div className="row">
        <Link className="icon-btn" to="/add" aria-label="إغلاق">
          <Icon name="close" size={22} stroke={2.4} />
        </Link>
        <h1>أضف عقارك</h1>
      </div>

      <Form method="post" encType="multipart/form-data" className="card pad stack" ref={form} noValidate onSubmit={onSubmit}>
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
