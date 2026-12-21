// Checks photos the moment they are picked, so a visitor on mobile data is told at once instead of after a long upload
// (the API checks again: an upload never gets past its limits).

export type PickProblem = { message: string };

/** The first problem with a set of picked files, or null when they are fine. Sizes are in bytes, `maxMegabytes` per photo. */
export function checkPickedImages(files: { name: string; size: number; type: string }[], maxCount: number, maxMegabytes: number): PickProblem | null {
  const notImage = files.find((f) => !f.type.startsWith("image/"));
  if (notImage) return { message: `«${notImage.name}» مش صورة. اختار صور بس.` };
  if (files.length > maxCount) return { message: `أقصى عدد ${maxCount} صور.` };
  const tooBig = files.find((f) => f.size > maxMegabytes * 1024 * 1024);
  if (tooBig) return { message: `الصورة «${tooBig.name}» أكبر من ${maxMegabytes} ميجا (حجمها ${(tooBig.size / 1024 / 1024).toFixed(1)} ميجا). اختار صورة أصغر.` };
  return null;
}
