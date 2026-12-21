import { useEffect, useRef } from "react";
import { FieldError } from "./FormParts";
import { PROPERTY_TYPES } from "~/lib/properties";
import type { AreaItem } from "~/lib/types";

const FINISHING = [
  ["Full", "كامل"],
  ["Half", "نصف تشطيب"],
  ["None", "بدون تشطيب"],
];

/** The values a property form starts with (a property being edited); enums by name, all optional. */
export type PropertyDefaults = {
  kind?: string;
  purpose?: string;
  type?: string;
  price?: number;
  size?: number;
  areaId?: number;
  rooms?: number | null;
  bathrooms?: number | null;
  floor?: number | null;
  finishing?: string | null;
  description?: string | null;
  mapUrl?: string | null;
  advertiserName?: string;
  advertiserPhone?: string;
  advertiserType?: string;
};

type Errors = Record<string, string> | undefined;

/**
 * What the listing is: offer or wanted, sale or rent, type, area, price, size, rooms (homes only), floor and finishing (not land), description.
 * `type` is the currently chosen type (the page keeps it, so rooms/floor fields can be hidden); `onType` reports a change.
 * `kind` is "Offer" (I have a property) or "Wanted" (I am looking for one); `onKind` reports a change. For a wanted listing the
 * price is the highest budget and the size the smallest, and the words change to match.
 * Shared by the public add form and the admin editor.
 */
export function PropertyDetailsFields({
  areas,
  d,
  errors,
  type,
  onType,
  kind,
  onKind,
  extra,
}: {
  /** Anything else for the collapsible "more details" part (the public form puts the photo picker here). */
  extra?: React.ReactNode;
  areas: AreaItem[];
  d?: PropertyDefaults | null;
  errors: Errors;
  type: string;
  onType: (t: string) => void;
  kind: string;
  onKind: (k: string) => void;
}) {
  const home = type === "" || type === "Apartment" || type === "House";
  const wanted = kind === "Wanted";
  // The optional details stay folded away on a new listing; they open by themselves when editing one, or when the API
  // refuses something inside them.
  const more = useRef<HTMLDetailsElement>(null);
  const problemInside = ["rooms", "bathrooms", "floor", "finishing", "description", "mapUrl", "images"].some((k) => errors?.[k]);
  useEffect(() => {
    if (problemInside && more.current) more.current.open = true;
  }, [problemInside]);
  return (
    <>
      <fieldset className="choices">
        <legend>إنت عايز إيه؟</legend>
        <label className="choice">
          <input type="radio" name="kind" value="Offer" checked={!wanted} onChange={() => onKind("Offer")} />
          <span>عندي عقار</span>
        </label>
        <label className="choice">
          <input type="radio" name="kind" value="Wanted" checked={wanted} onChange={() => onKind("Wanted")} />
          <span>محتاج عقار</span>
        </label>
      </fieldset>

      <fieldset className="choices">
        <legend>{wanted ? "عايز تشتري ولا تستأجر؟" : "عايز تبيع ولا تأجّر؟"}</legend>
        <label className="choice">
          <input type="radio" name="purpose" value="Sale" required defaultChecked={d?.purpose === "Sale"} />
          <span>{wanted ? "شراء" : "بيع"}</span>
        </label>
        <label className="choice">
          <input type="radio" name="purpose" value="Rent" required defaultChecked={d?.purpose === "Rent"} />
          <span>{wanted ? "استئجار" : "إيجار"}</span>
        </label>
      </fieldset>
      <FieldError errors={errors} name="purpose" />

      <fieldset className="choices">
        <legend>إيه نوع العقار؟</legend>
        {Object.entries(PROPERTY_TYPES).map(([k, v]) => (
          <label className="choice" key={k}>
            <input type="radio" name="type" value={k} required defaultChecked={d?.type === k} onChange={() => onType(k)} />
            <span>{v}</span>
          </label>
        ))}
      </fieldset>
      <FieldError errors={errors} name="type" />

      <label className="field">
        فين؟
        <select className="input" name="areaId" required defaultValue={d?.areaId ?? ""}>
          <option value="">اختار المنطقة</option>
          {areas.map((a) => (
            <option key={a.id} value={a.id}>
              {a.name}
            </option>
          ))}
        </select>
        <FieldError errors={errors} name="areaId" />
      </label>
      <div className="grid-2">
        <label className="field">
          {wanted ? "أقصى ميزانية (بالجنيه)" : "السعر (بالجنيه)"}
          <input className="input" name="price" type="number" min={1} step={1} inputMode="numeric" placeholder="مثال: 1450000" required defaultValue={d?.price} />
          <span className="hint">للإيجار: الإيجار الشهري</span>
          <FieldError errors={errors} name="price" />
        </label>
        <label className="field">
          {wanted ? "أقل مساحة (متر)" : "المساحة (متر)"}
          <input className="input" name="size" type="number" min={1} inputMode="numeric" placeholder="مثال: 140" required defaultValue={d?.size} />
          <FieldError errors={errors} name="size" />
        </label>
      </div>
      <details className="more-details" ref={more} open={Boolean(d)}>
        <summary>تفاصيل إضافية (اختياري)</summary>
        <div className="stack" style={{ marginTop: 12 }}>
          <div className="grid-2" hidden={!home}>
            <label className="field">
              {wanted ? "عدد الغرف المطلوب" : "عدد الغرف"}
              <input className="input" name="rooms" type="number" min={0} max={50} inputMode="numeric" disabled={!home} defaultValue={d?.rooms ?? ""} />
            </label>
            <label className="field">
              عدد الحمامات
              <input className="input" name="bathrooms" type="number" min={0} max={20} inputMode="numeric" disabled={!home} defaultValue={d?.bathrooms ?? ""} />
            </label>
          </div>
          <div className="grid-2" hidden={type === "Land"}>
            <label className="field">
              الدور
              <input className="input" name="floor" type="number" min={-2} max={100} inputMode="numeric" disabled={type === "Land"} defaultValue={d?.floor ?? ""} />
              <span className="hint">(0 = أرضي)</span>
            </label>
            <label className="field">
              التشطيب
              <select className="input" name="finishing" defaultValue={d?.finishing ?? ""} disabled={type === "Land"}>
                <option value="">—</option>
                {FINISHING.map(([v, ar]) => (
                  <option key={v} value={v}>
                    {ar}
                  </option>
                ))}
              </select>
            </label>
          </div>
          <label className="field">
            {wanted ? "اكتب طلبك" : "وصف العقار"}{" "}
            <span className="hint">{wanted ? "(المواصفات اللي بتدوّر عليها، القرب من المدارس والمواصلات…)" : "(الدور، التشطيب، القرب من المدارس والمواصلات…)"}</span>
            <textarea className="input" name="description" maxLength={2000} defaultValue={d?.description ?? ""} />
          </label>
          {!wanted && (
            <label className="field">
              لينك الخريطة <span className="hint">(اختياري — من جوجل ماب)</span>
              <input className="input ltr" name="mapUrl" type="url" placeholder="https://maps.app.goo.gl/…" maxLength={500} defaultValue={d?.mapUrl ?? ""} />
              <FieldError errors={errors} name="mapUrl" />
            </label>
          )}
          {extra}
        </div>
      </details>
    </>
  );
}

/** Who is advertising: name, mobile number, owner or broker, map link. */
export function PropertyContactFields({ d, errors, kind = "Offer" }: { d?: PropertyDefaults | null; errors: Errors; kind?: string }) {
  return (
    <>
      <label className="field">
        اسمك إيه؟
        <input className="input" name="advertiserName" autoComplete="name" required maxLength={100} defaultValue={d?.advertiserName} />
        <FieldError errors={errors} name="advertiserName" />
      </label>
      <label className="field">
        رقم موبايلك (واتساب)
        <input className="input ltr" name="advertiserPhone" inputMode="tel" autoComplete="tel" placeholder="01xxxxxxxxx" required maxLength={20} defaultValue={d?.advertiserPhone} />
        <FieldError errors={errors} name="advertiserPhone" />
      </label>
      <fieldset className="choices">
        <legend>إنت مين؟</legend>
        <label className="choice">
          <input type="radio" name="advertiserType" value="Owner" required defaultChecked={(d?.advertiserType ?? "Owner") === "Owner"} />
          <span>{kind === "Wanted" ? "أنا اللي محتاج" : "مالك العقار"}</span>
        </label>
        <label className="choice">
          <input type="radio" name="advertiserType" value="Broker" required defaultChecked={d?.advertiserType === "Broker"} />
          <span>{kind === "Wanted" ? "سمسار بدوّر لعميل" : "سمسار"}</span>
        </label>
      </fieldset>
      <FieldError errors={errors} name="advertiserType" />

    </>
  );
}
