// /admin/login — first step of the admin sign-in (port of Admin/Login.cshtml). The API checks the password
// (Identity, lockout) and sets the session cookie; this page only passes the cookies on to the browser.
import { Form, data, redirect } from "react-router";
import type { Route } from "./+types/admin-login";
import { FormError } from "~/components/FormParts";
import { adminCall, withCookies } from "~/lib/api.server";
import { safeReturn } from "~/lib/admin";
import { pageMeta } from "~/lib/meta";
import type { LoginResult } from "~/lib/types";

export async function loader({ request }: Route.LoaderArgs) {
  const me = await adminCall(request, "GET", "/api/v1/admin/me", undefined, { allowAnonymous: true });
  if (me.status === 200) throw redirect("/admin");
  return { returnUrl: safeReturn(new URL(request.url).searchParams.get("returnUrl")) };
}

export async function action({ request }: Route.ActionArgs) {
  const form = await request.formData();
  const email = String(form.get("email") ?? "");
  const returnUrl = safeReturn(String(form.get("returnUrl") ?? ""));
  const res = await adminCall<LoginResult>(
    request,
    "POST",
    "/api/v1/admin/login",
    { email, password: String(form.get("password") ?? "") },
    { allowAnonymous: true },
  );
  const headers = withCookies(res.setCookies);
  if (res.data?.status === "ok") return redirect(returnUrl, { headers });
  if (res.data?.status === "twoFactor") return redirect(`/admin/login/code?returnUrl=${encodeURIComponent(returnUrl)}`, { headers });
  return data({ error: res.data?.error ?? "حصلت مشكلة، جرّب تاني.", email }, { status: 400, headers });
}

export function meta({ matches, location }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({ ...root, location, title: "دخول المسؤول", noIndex: true });
}

export default function AdminLogin({ loaderData, actionData }: Route.ComponentProps) {
  return (
    <div className="page narrow" style={{ margin: "0 auto", maxWidth: 440 }}>
      <Form method="post" className="card pad stack">
        <h1>دخول المسؤول</h1>
        <FormError message={actionData?.error} />
        <label className="field">
          الإيميل
          <input className="input ltr" type="email" name="email" autoComplete="username" required defaultValue={actionData?.email ?? ""} />
        </label>
        <label className="field">
          كلمة السر
          <input className="input ltr" type="password" name="password" autoComplete="current-password" required />
        </label>
        <input type="hidden" name="returnUrl" value={loaderData.returnUrl} />
        <button className="btn btn-primary btn-block" type="submit">
          دخول
        </button>
      </Form>
    </div>
  );
}
