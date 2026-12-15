// Server-only: sends a submitted form to the API and turns the answer into a redirect (success) or the
// errors to show next to the fields (refused). Shared by the add-place, add-property and report forms.
import { data, redirect } from "react-router";
import { apiPost } from "./api.server";

/** What a refused form sends back to its page: a general message and/or one message per field name. */
export type FormErrors = { error?: string | null; fields?: Record<string, string> };

/** Copies the browser's form (fields and photos) into a new FormData for the API. */
export function copyForm(form: FormData): FormData {
  const out = new FormData();
  for (const [k, v] of form.entries()) {
    if (typeof v === "string") out.append(k, v);
    else if (v.size > 0) out.append(k, v, v.name); // an empty file picker sends an empty file: leave it out
  }
  return out;
}

/** POST a multipart form (photos included). 204 → redirect to `to`; 400 → the API's messages. */
export async function submitMultipart(request: Request, path: string, form: FormData, to: string) {
  form.delete("intent");
  const res = await apiPost<FormErrors>(request, path, copyForm(form));
  if (res.status === 204) return redirect(to);
  return data<FormErrors>(res.data ?? { error: "حصلت مشكلة، جرّب تاني." }, { status: 400 });
}

/** POST a JSON body (reports). Same answers as submitMultipart. */
export async function submitJson(request: Request, path: string, body: unknown, to: string) {
  const res = await apiPost<FormErrors>(request, path, body);
  if (res.status === 204) return redirect(to);
  return data<FormErrors>(res.data ?? { error: "حصلت مشكلة، جرّب تاني." }, { status: 400 });
}
