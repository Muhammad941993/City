import { useEffect, useRef } from "react";
import { FieldError } from "./FormParts";
import type { PlaceFormOptions } from "~/lib/types";

const DAYS: [string, string][] = [
  ["Saturday", "السبت"],
  ["Sunday", "الأحد"],
  ["Monday", "الاثنين"],
  ["Tuesday", "الثلاثاء"],
  ["Wednesday", "الأربعاء"],
  ["Thursday", "الخميس"],
  ["Friday", "الجمعة"],
];

/** The values a place form starts with (a place being corrected or edited); all optional. */
export type PlaceDefaults = {
  name?: string;
  categoryId?: number;
  areaId?: number;
  phone?: string;
  whatsApp?: string | null;
  address?: string | null;
  mapUrl?: string | null;
  description?: string | null;
  is24Hours?: boolean;
  opensAt?: string | null;
  closesAt?: string | null;
  weeklyDayOff?: string | null;
  submitterName?: string | null;
  submitterPhone?: string | null;
};

/**
 * All the fields of a place (shared by the public add form, the correction form and the admin editor).
 * Field names are the ones the API reads; `errors` are its messages per field.
 * Up front: name, category, area and phone (the only required ones). Everything else sits in a folded "more details" part that opens
 * by itself when a place is being edited or when the API refuses something inside it. `extra` goes at the end of that part
 * (the public form puts the photo picker there).
 */
export function PlaceFields({
  options,
  c,
  errors,
  extra,
}: {
  options: Pick<PlaceFormOptions, "categories" | "areas">;
  c?: PlaceDefaults | null;
  errors?: Record<string, string>;
  extra?: React.ReactNode;
}) {
  const more = useRef<HTMLDetailsElement>(null);
  const problemInside = ["whatsApp", "address", "mapUrl", "description", "opensAt", "closesAt", "weeklyDayOff", "submitterName", "submitterPhone", "images"].some((k) => errors?.[k]);
  useEffect(() => {
    if (problemInside && more.current) more.current.open = true;
  }, [problemInside]);

  return (
    <>
      <label className="field">
        اسم المكان
        <input className="input" name="name" placeholder="مثال: صيدلية النور" defaultValue={c?.name} maxLength={150} required />
        <FieldError errors={errors} name="name" />
      </label>
      <label className="field">
        التصنيف
        <select className="input" name="categoryId" defaultValue={c?.categoryId ?? ""} required>
          <option value="">اختار…</option>
          {options.categories.map((cat) => (
            <optgroup key={cat.id} label={cat.name}>
              <option value={cat.id}>{cat.name} (عام)</option>
              {cat.children?.map((s) => (
                <option key={s.id} value={s.id}>
                  {s.name}
                </option>
              ))}
            </optgroup>
          ))}
        </select>
        <FieldError errors={errors} name="categoryId" />
      </label>
      <label className="field">
        المنطقة
        <select className="input" name="areaId" defaultValue={c?.areaId ?? ""} required>
          <option value="">اختار المنطقة…</option>
          {options.areas.map((a) => (
            <option key={a.id} value={a.id}>
              {a.name}
            </option>
          ))}
        </select>
        <FieldError errors={errors} name="areaId" />
      </label>
      <label className="field">
        رقم التليفون
        <input className="input ltr" name="phone" inputMode="tel" placeholder="01xxxxxxxxx" defaultValue={c?.phone} maxLength={20} required />
        <FieldError errors={errors} name="phone" />
      </label>

      <details className="more-details" ref={more} open={Boolean(c)}>
        <summary>تفاصيل إضافية (اختياري)</summary>
        <div className="stack" style={{ marginTop: 12 }}>
          <label className="field">
            رقم واتساب <span className="hint">(لو مختلف عن رقم التليفون)</span>
            <input className="input ltr" name="whatsApp" inputMode="tel" placeholder="01xxxxxxxxx" defaultValue={c?.whatsApp ?? ""} maxLength={20} />
            <FieldError errors={errors} name="whatsApp" />
          </label>
          <label className="field">
            العنوان
            <input className="input" name="address" placeholder="الشارع، بجوار…" defaultValue={c?.address ?? ""} maxLength={300} />
          </label>
          <label className="field">
            لينك الخريطة <span className="hint">(من جوجل ماب)</span>
            <input className="input ltr" name="mapUrl" type="url" placeholder="https://maps.app.goo.gl/…" defaultValue={c?.mapUrl ?? ""} maxLength={500} />
            <FieldError errors={errors} name="mapUrl" />
          </label>
          <label className="field">
            وصف قصير <span className="hint">(الخدمات اللي بتقدمها)</span>
            <textarea className="input" name="description" maxLength={1000} defaultValue={c?.description ?? ""} />
          </label>

          <fieldset className="stack" style={{ border: 0, padding: 0, margin: 0 }}>
            <legend style={{ fontWeight: 700, marginBottom: 6 }}>مواعيد العمل</legend>
            <label className="check">
              <input type="checkbox" name="is24Hours" value="true" defaultChecked={c?.is24Hours} /> مفتوح 24 ساعة
            </label>
            <div className="grid-2">
              <label className="field">
                بيفتح الساعة
                <input className="input" name="opensAt" type="time" defaultValue={c?.opensAt ?? ""} />
                <FieldError errors={errors} name="opensAt" />
              </label>
              <label className="field">
                بيقفل الساعة
                <input className="input" name="closesAt" type="time" defaultValue={c?.closesAt ?? ""} />
              </label>
            </div>
            <label className="field">
              يوم الإجازة
              <select className="input" name="weeklyDayOff" defaultValue={c?.weeklyDayOff ?? ""}>
                <option value="">مفيش إجازة</option>
                {DAYS.map(([v, ar]) => (
                  <option key={v} value={v}>
                    {ar}
                  </option>
                ))}
              </select>
            </label>
          </fieldset>

          <label className="field">
            اسمك <span className="hint">(اختياري)</span>
            <input className="input" name="submitterName" maxLength={100} />
          </label>
          <label className="field">
            رقمك للتواصل <span className="hint">(مش هيظهر للناس)</span>
            <input className="input ltr" name="submitterPhone" inputMode="tel" maxLength={20} />
            <FieldError errors={errors} name="submitterPhone" />
          </label>
          {extra}
        </div>
      </details>
    </>
  );
}
