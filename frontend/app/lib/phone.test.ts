import { describe, expect, it } from "vitest";
import { isEgyptMobile, normalizePhone } from "./phone";

describe("isEgyptMobile", () => {
  it.each(["01012345678", "010 1234 5678", "010-1234-5678", "01112345678", "01212345678", "01512345678", "+201012345678", "00201012345678", "٠١٠١٢٣٤٥٦٧٨"])(
    "accepts %s",
    (n) => expect(isEgyptMobile(n)).toBe(true),
  );
  it.each(["", "   ", "0101234567", "010123456", "010123", "0101234567890", "01312345678", "02212345678", "abc", "123"])(
    "refuses %j (empty, under 11 digits, over 11 or a wrong prefix)",
    (n) => expect(isEgyptMobile(n)).toBe(false),
  );
  it("turns +20 and Arabic digits into the local form", () => {
    expect(normalizePhone("+20 101 234 5678")).toBe("01012345678");
    expect(normalizePhone("٠١٠١٢٣٤٥٦٧٨")).toBe("01012345678");
  });
});
