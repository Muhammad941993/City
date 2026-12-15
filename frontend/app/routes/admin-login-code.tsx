// /admin/login/code — second step: the authenticator code, or a one-time recovery code (port of Admin/LoginCode.cshtml).
import { Form, Link, data, redirect, useSearchParams } from "react-router";
import type { Route } from "./+types/admin-login-code";
import { FormError } from "~/components/FormParts";
import { adminCall, withCookies } from "~/lib/api.server";
import { safeReturn } from "~/lib/admin";
import { pageMeta } from "~/lib/meta";
import type { LoginResult } from "~/lib/types";

export async function action({ request }: Route.ActionArgs) {
  const form = await request.formData();
  const returnUrl = safeReturn(String(form.get("returnUrl") ?? ""));
  const recovery = form.get("recovery") === "true";
  const res = await adminCall<LoginResult>(
    request,
    "POST",
    "/api/v1/admin/login/code",
    { code: String(form.get("code") ?? ""), remember: form.get("remember") === "true", recovery },
    { allowAnonymous: true },
  );
  const headers = withCookies(res.setCookies);
  if (res.data?.status === "ok") return redirect(returnUrl, { headers });
  // The short-lived cookie of the password step is gone (too slow, or skipped): start again.
  if (res.data?.status === "restart") return redirect("/admin/login", { headers });
  return data({ error: res.data?.error ?? "حصلت مشكلة، جرّب تاني." }, { status: 400, headers });
}

export function meta({ matches, location }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({ ...root, location, title: "كود التحقق", noIndex: true });
}

export default function AdminLoginCode({ actionData }: Route.ComponentProps) {
  const [params] = useSearchParams();
  const recovery = params.get("recovery") === "true";
  const returnUrl = safeReturn(params.get("returnUrl"));
  const other = `/admin/login/code?${recovery ? "" : "recovery=true&"}returnUrl=${encodeURIComponent(returnUrl)}`;
  return (
    <div className="page narrow" style={{ margin: "0 auto", maxWidth: 440 }}>
      <Form method="post" className="card pad stack">
        <h1>{recovery ? "كود الاسترجاع" : "كود التحقق"}</h1>
        <p className="muted small">
          {recovery
            ? "اكتب واحد من أكواد الاسترجاع اللي حفظتها. كل كود بيشتغل مرة واحدة."
            : "افتح تطبيق المصادقة على تليفونك واكتب الكود المكوّن من 6 أرقام."}
        </p>
        <FormError message={actionData?.error} />
        <label className="field">
          {recovery ? "كود الاسترجاع" : "الكود"}
          <input
            className="input ltr"
            name="code"
            required
            autoFocus
            autoComplete="one-time-code"
            inputMode={recovery ? "text" : "numeric"}
            maxLength={24}
          />
        </label>
        {!recovery && (
          <label className="field" style={{ flexDirection: "row", gap: 8, alignItems: "center" }}>
            <input type="checkbox" name="remember" value="true" /> افتكر المتصفح ده 30 يوم
          </label>
        )}
        <input type="hidden" name="recovery" value={String(recovery)} />
        <input type="hidden" name="returnUrl" value={returnUrl} />
        <button className="btn btn-primary btn-block" type="submit">
          دخول
        </button>
        <Link to={other}>{recovery ? "استخدم كود من التطبيق" : "استخدم كود استرجاع"}</Link>
      </Form>
    </div>
  );
}
