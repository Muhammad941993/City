// Helpers for the property pages: Arabic labels of the API's enum names, the filters we accept in the address,
// and links that change one filter while keeping the others (was PropertiesModel.Link in Razor).

export const PROPERTY_TYPES: Record<string, string> = {
  Apartment: "شقة",
  House: "بيت",
  Land: "أرض",
  Shop: "محل",
  Warehouse: "مخزن",
};

export const PROPERTY_SORTS: Record<string, string> = {
  Newest: "الأحدث",
  PriceAsc: "الأقل سعراً",
  PriceDesc: "الأعلى سعراً",
};

export const ADVERTISERS = ["Owner", "Broker"] as const;

const ENUM_FILTERS: Record<string, string[]> = {
  purpose: ["Sale", "Rent"],
  type: Object.keys(PROPERTY_TYPES),
  advertiser: [...ADVERTISERS],
  sort: Object.keys(PROPERTY_SORTS),
  // Offers (the default, left out of the address) or what visitors are looking for.
  kind: ["Offer", "Wanted"],
};
const NUMBER_FILTERS = ["area", "minPrice", "maxPrice", "minSize", "maxSize", "p"];

/** Only the filters the API knows, with valid values; anything else in the address is dropped. */
export function cleanPropertyQuery(q: URLSearchParams): URLSearchParams {
  const out = new URLSearchParams();
  for (const [key, allowed] of Object.entries(ENUM_FILTERS)) {
    const v = q.get(key);
    if (v && allowed.includes(v)) out.set(key, v);
  }
  for (const key of NUMBER_FILTERS) {
    const v = q.get(key);
    if (v && /^\d{1,12}$/.test(v)) out.set(key, v);
  }
  return out;
}

/** /properties with the current (cleaned) filters, some changed (null/"" removes one). The page number resets. */
export function propertiesLink(current: URLSearchParams, changes: Record<string, string | number | null> = {}) {
  const q = cleanPropertyQuery(current);
  q.delete("p");
  for (const [k, v] of Object.entries(changes)) {
    if (v === null || v === "") q.delete(k);
    else q.set(k, String(v));
  }
  const s = q.toString();
  return "/properties" + (s ? `?${s}` : "");
}

/** True when any filter other than the sale/rent tab is set (the "مفعّلة" badge and the "clear" button). */
export function hasAdvancedFilters(q: URLSearchParams) {
  return ["kind", "type", "area", "minPrice", "maxPrice", "minSize", "maxSize", "advertiser", "sort"].some((k) => q.has(k));
}
