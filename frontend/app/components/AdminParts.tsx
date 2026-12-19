import { Form } from "react-router";
import { photoUrl } from "~/lib/api";

/** A one-button admin form (posts `intent` and optional extra fields to the page's action), with an optional confirmation. */
export function ActionButton({
  intent,
  label,
  className = "btn btn-sm",
  confirm,
  extra,
}: {
  intent: string;
  label: React.ReactNode;
  className?: string;
  confirm?: string;
  extra?: Record<string, string | number>;
}) {
  return (
    <Form method="post" onSubmit={confirm ? (e) => !window.confirm(confirm) && e.preventDefault() : undefined} preventScrollReset>
      <input type="hidden" name="intent" value={intent} />
      {Object.entries(extra ?? {}).map(([k, v]) => (
        <input key={k} type="hidden" name={k} value={v} />
      ))}
      <button className={className}>{label}</button>
    </Form>
  );
}

/** Photos already saved on a place or listing, each with a delete button. */
export function SavedImages({ images }: { images: { id: number; thumbUrl: string }[] }) {
  if (images.length === 0) return null;
  return (
    <section className="card pad stack">
      <h2>الصور ({images.length})</h2>
      <div className="thumbs">
        {images.map((img) => (
          <Form method="post" className="stack" style={{ gap: 4 }} key={img.id} preventScrollReset>
            <input type="hidden" name="intent" value="deleteImage" />
            <input type="hidden" name="imageId" value={img.id} />
            <img src={photoUrl(img.thumbUrl)} alt="" />
            <button className="btn btn-danger btn-sm" aria-label="حذف الصورة">
              حذف
            </button>
          </Form>
        ))}
      </div>
    </section>
  );
}

/** Reject box: a reason and a red button. */
export function RejectBox({ intent = "reject" }: { intent?: string }) {
  return (
    <Form method="post" className="inline-form" preventScrollReset>
      <input type="hidden" name="intent" value={intent} />
      <input className="input" name="reason" placeholder="سبب الرفض" aria-label="سبب الرفض" maxLength={300} />
      <button className="btn btn-danger btn-sm">رفض</button>
    </Form>
  );
}
