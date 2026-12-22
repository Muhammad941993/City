// "Install the site like an app" (decision 057): the rules, free of React and of direct browser access so they can be
// unit-tested with Vitest. The browser side (events, storage, the button) is in components/Install.tsx.

/** What to do when the browser gives us no install window to open. */
export type InstallHelp = "ios" | "android" | "desktop" | "inapp";

/** Which manual steps fit this browser. iPadOS calls itself a Mac, so a Mac with a touch screen counts as an iPad. */
export function helpFor(userAgent: string, maxTouchPoints: number): InstallHelp {
  // Browsers built into Facebook, Messenger and Instagram cannot install anything.
  if (/FBAN|FBAV|FB_IAB|Instagram/i.test(userAgent)) return "inapp";
  if (/iPhone|iPad|iPod/.test(userAgent) || (/Macintosh/.test(userAgent) && maxTouchPoints > 1)) return "ios";
  return /Android/.test(userAgent) ? "android" : "desktop";
}

export const CARD_EVERY_MS = 30 * 24 * 60 * 60 * 1000;

/**
 * Whether the home page card is shown. `lastSeen` is when the visitor last had it on screen (null = never) and
 * `seenThisVisit` keeps it in place for the rest of that visit. A time in the future (the phone's clock was wrong)
 * counts as "never", otherwise the card could stay away for years.
 */
export function cardIsDue(lastSeen: number | null, seenThisVisit: boolean, now: number): boolean {
  if (seenThisVisit || lastSeen === null || !Number.isFinite(lastSeen) || lastSeen > now) return true;
  return now - lastSeen >= CARD_EVERY_MS;
}
