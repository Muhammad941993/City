import { Form, useNavigation } from "react-router";
import { FormError } from "./FormParts";
import { Icon } from "./Icon";
import { Turnstile } from "./Turnstile";
import type { FormErrors } from "~/lib/forms.server";

/**
 * "Report a problem" box on a place or listing page (port of the <details> report forms in Razor).
 * On a place it also has «طلب حذف الرقم» (remove my number) and a link to suggest a correction.
 * The page's `action` sends it to the API; `result` is what the action returned when the API refused it.
 */
export function ReportForm({
  kind,
  siteKey,
  result,
  editHref,
}: {
  kind: "place" | "property";
  siteKey: string | null | undefined;
  result?: FormErrors;
  editHref?: string;
}) {
  const busy = useNavigation().state === "submitting";
  const place = kind === "place";
  return (
    <details className="card pad" open={result?.error ? true : undefined}>
      <summary style={{ cursor: "pointer", fontWeight: 700, minHeight: 44, display: "flex", alignItems: "center", gap: 8 }}>
        <Icon name="flag" size={20} /> {place ? "بلّغ عن خطأ أو اطلب حذف الرقم" : "فيه مشكلة في الإعلان؟ بلّغنا"}
      </summary>
      <Form method="post" className="stack" style={{ marginTop: 12 }}>
        {place && (
          <div className="notice" role="note">
            <b>الرقم ده رقمك ومش عايزه يظهر؟</b> اضغط «طلب حذف الرقم» تحت. بنراجع الطلبات دي الأول قبل أي حاجة تانية.
          </div>
        )}
        <label className="field">
          {place ? "إيه الغلط؟ " : "إيه المشكلة؟"}
          {place && <span className="hint">(مطلوب للبلاغ، واختياري لطلب الحذف)</span>}
          <textarea
            className="input"
            name="message"
            maxLength={place ? 450 : 500}
            placeholder={place ? "مثال: الرقم ده مش شغال، أو المحل نقل" : "مثال: العقار اتباع، السعر غلط، المعلن سمسار مش مالك"}
          />
        </label>
        <FormError message={result?.error} />
        <Turnstile siteKey={siteKey} resetOn={result} />
        {place ? (
          <div className="actions">
            <button className="btn btn-primary" type="submit" name="intent" value="report" disabled={busy}>
              ابعت البلاغ
            </button>
            <button className="btn btn-danger" type="submit" name="intent" value="remove" disabled={busy}>
              طلب حذف الرقم
            </button>
          </div>
        ) : (
          <button className="btn btn-primary" type="submit" name="intent" value="report" disabled={busy}>
            ابعت البلاغ
          </button>
        )}
        {editHref && (
          <a className="small" href={editHref}>
            أو اقترح تعديل البيانات بنفسك
          </a>
        )}
      </Form>
    </details>
  );
}
