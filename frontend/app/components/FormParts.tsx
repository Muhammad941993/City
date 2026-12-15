import { useEffect, useState } from "react";

/** The message the API gave for one field (or nothing). */
export function FieldError({ errors, name }: { errors?: Record<string, string>; name: string }) {
  const msg = errors?.[name];
  return msg ? (
    <span className="error" role="alert">
      {msg}
    </span>
  ) : null;
}

/** The form-wide message (spam check failed, bad request...). */
export function FormError({ message }: { message?: string | null }) {
  return message ? (
    <div className="notice notice-err" role="alert">
      {message}
    </div>
  ) : null;
}

/**
 * A photo picker with small previews (was data-preview in site.js). The files stay in the input, so the form sends
 * them as they are; the previews only show what was chosen.
 */
export function ImagePicker({ name, max, required, error, label }: { name: string; max: number; required?: boolean; error?: string; label: React.ReactNode }) {
  const [urls, setUrls] = useState<string[]>([]);
  useEffect(() => () => urls.forEach(URL.revokeObjectURL), [urls]);

  return (
    <>
      {label}
      <input
        type="file"
        name={name}
        accept="image/*"
        multiple
        required={required}
        className="file-input"
        onChange={(e) => setUrls(Array.from(e.currentTarget.files ?? []).filter((f) => f.type.startsWith("image/")).slice(0, max).map((f) => URL.createObjectURL(f)))}
      />
      {error && (
        <span className="error" role="alert">
          {error}
        </span>
      )}
      <div className="thumbs">
        {urls.map((u) => (
          <img key={u} src={u} alt="" />
        ))}
      </div>
    </>
  );
}
