import { describe, expect, it } from "vitest";
import { CARD_EVERY_MS, cardIsDue, helpFor } from "./install";

const IPHONE = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 Version/18.0 Mobile/15E148 Safari/604.1";
const MAC = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 Version/18.0 Safari/605.1.15";
const ANDROID = "Mozilla/5.0 (Linux; Android 15; Pixel 8) AppleWebKit/537.36 Chrome/140.0 Mobile Safari/537.36";

describe("helpFor", () => {
  it("picks the steps for the device", () => {
    expect(helpFor(IPHONE, 5)).toBe("ios");
    expect(helpFor(ANDROID, 5)).toBe("android");
    expect(helpFor("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/140.0", 0)).toBe("desktop");
  });
  it("tells an iPad from a Mac by its touch screen", () => {
    expect(helpFor(MAC, 5)).toBe("ios");
    expect(helpFor(MAC, 0)).toBe("desktop");
  });
  it("sends Facebook, Messenger and Instagram visitors to a real browser", () => {
    expect(helpFor(`${ANDROID} [FB_IAB/FB4A;FBAV/500.0]`, 5)).toBe("inapp");
    expect(helpFor(`${IPHONE} [FBAN/MessengerForiOS]`, 5)).toBe("inapp");
    expect(helpFor(`${IPHONE} Instagram 350.0`, 5)).toBe("inapp");
  });
});

describe("cardIsDue", () => {
  const now = Date.UTC(2026, 11, 22);
  it("shows to a new visitor and stays for that visit", () => {
    expect(cardIsDue(null, false, now)).toBe(true);
    expect(cardIsDue(now - 1000, true, now)).toBe(true);
  });
  it("hides on later visits and returns after 30 days", () => {
    expect(cardIsDue(now - 1000, false, now)).toBe(false);
    expect(cardIsDue(now - CARD_EVERY_MS + 1, false, now)).toBe(false);
    expect(cardIsDue(now - CARD_EVERY_MS, false, now)).toBe(true);
  });
  it("ignores a broken or future time", () => {
    expect(cardIsDue(NaN, false, now)).toBe(true);
    expect(cardIsDue(now + 1000, false, now)).toBe(true);
  });
});
