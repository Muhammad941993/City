// Small pure helpers of the admin pages (kept apart from the route files so they can be unit-tested).

/** Only addresses inside the admin area are valid places to go back to after signing in (no other sites, no "//host"). */
export function safeReturn(value: string | null | undefined): string {
  return value && /^\/admin(\/[\w\-/?=&%.]*)?$/.test(value) ? value : "/admin";
}

/** Confirmation texts shown after a queue action: the address carries only a key from this list, never free text. */
export const DONE_MESSAGES: Record<string, string> = {
  propertyApproved: "تم نشر الإعلان لمدة 30 يوم.",
  propertyRejected: "تم رفض الإعلان.",
  propertyRenewed: "تم تجديد الإعلان 30 يوم.",
  propertyClosed: "تم تعليم الإعلان: تم البيع / التأجير.",
  placeApproved: "تم نشر البيانات.",
  placeRejected: "تم الرفض.",
  placeHidden: "تم إخفاء المكان وإغلاق الطلب.",
};
