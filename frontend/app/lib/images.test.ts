import { describe, expect, it } from "vitest";
import { checkPickedImages } from "./images";

const MB = 1024 * 1024;
const img = (name: string, size: number, type = "image/jpeg") => ({ name, size, type });

describe("checkPickedImages", () => {
  it("accepts photos within the count and size limits", () => {
    expect(checkPickedImages([img("a.jpg", 3 * MB), img("b.png", 8 * MB, "image/png")], 5, 8)).toBeNull();
    expect(checkPickedImages([], 5, 8)).toBeNull();
  });
  it("refuses a photo over the size limit and says how big it is", () => {
    const p = checkPickedImages([img("a.jpg", 1 * MB), img("big.jpg", 9.5 * MB)], 5, 8);
    expect(p?.message).toContain("big.jpg");
    expect(p?.message).toContain("8 ميجا");
    expect(p?.message).toContain("9.5");
  });
  it("refuses too many photos", () => {
    expect(checkPickedImages(Array.from({ length: 6 }, (_, i) => img(`${i}.jpg`, MB)), 5, 8)?.message).toContain("5");
  });
  it("refuses files that are not images", () => {
    expect(checkPickedImages([img("doc.pdf", MB, "application/pdf")], 5, 8)?.message).toContain("doc.pdf");
    expect(checkPickedImages([img("noname", MB, "")], 5, 8)).not.toBeNull();
  });
});
