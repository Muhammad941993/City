import { useEffect, useState } from "react";
import { checkPickedImages } from "~/lib/images";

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
export function ImagePicker({
  name,
  max,
  maxMegabytes = 5,
  required,
  error,
  label,
}: {
  name: string;
  max: number;
  /** The most one photo may weigh; a bigger one is refused here, before anything is uploaded. */
  maxMegabytes?: number;
  required?: boolean;
  error?: string;
  label: React.ReactNode;
}) {
  const [urls, setUrls] = useState<string[]>([]);
  const [problem, setProblem] = useState<string | null>(null);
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
        onChange={(e) => {
          const files = Array.from(e.currentTarget.files ?? []);
          const found = checkPickedImages(files, max, maxMegabytes);
          if (found) {
            // Nothing wrong is kept: the choice is emptied so it cannot be sent by mistake.
            e.currentTarget.value = "";
            setUrls([]);
            setProblem(found.message);
            return;
          }
          setProblem(null);
          setUrls(files.map((f) => URL.createObjectURL(f)));
        }}
      />
      {(problem ?? error) && (
        <span className="error" role="alert">
          {problem ?? error}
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
