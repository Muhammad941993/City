// The same mobile-number rule as the API (Domain/Phone.cs), so a wrong number is caught in the browser before anything is sent.

/** Digits only: Arabic-Indic digits become 0-9, spaces and dashes go, +20 / 0020 become a leading 0. */
export function normalizePhone(input: string): string {
  const latin = input
    .replace(/[٠-٩]/g, (c) => String(c.charCodeAt(0) - 0x0660))
    .replace(/[۰-۹]/g, (c) => String(c.charCodeAt(0) - 0x06f0));
  let digits = latin.replace(/\D/g, "");
  if (digits.startsWith("0020")) digits = "0" + digits.slice(4);
  else if (digits.startsWith("20") && digits.length === 12) digits = "0" + digits.slice(2);
  return digits;
}

/** An Egyptian mobile number: 11 digits starting with 010, 011, 012 or 015. */
export function isEgyptMobile(input: string): boolean {
  return /^01[0125]\d{8}$/.test(normalizePhone(input));
}

export const PHONE_MESSAGE = "رقم الموبايل لازم يكون 11 رقم ويبدأ بـ 010 أو 011 أو 012 أو 015";
