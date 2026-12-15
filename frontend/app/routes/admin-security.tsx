// /admin/security — turn 2-step login (authenticator app + recovery codes) on or off (port of Admin/Security.cshtml).
// The recovery codes come back once, in this page's action answer; they are kept in memory only, never in the address or a cookie.
import { Form, data, useActionData } from "react-router";
import type { Route } from "./+types/admin-security";
import { AdminNav } from "~/components/AdminNav";
import { adminCall, withCookies } from "~/lib/api.server";
import { pageMeta } from "~/lib/meta";
import type { ActionMessage, AdminSecurity, EnableTwoFactorResult } from "~/lib/types";

export async function loader({ request }: Route.LoaderArgs) {
  const res = await adminCall<AdminSecurity>(request, "GET", "/api/v1/admin/security");
  return res.data!;
}

export async function action({ request }: Route.ActionArgs) {
  const form = await request.formData();
  const intent = String(form.get("intent") ?? "");
  const code = String(form.get("code") ?? "").slice(0, 20);
  if (intent === "enable") {
    const res = await adminCall<EnableTwoFactorResult & ActionMessage>(request, "POST", "/api/v1/admin/security/enable", { code });
    // Turning it on refreshes the sign-in cookie, so the browser must receive the new one.
    const headers = withCookies(res.setCookies);
    if (res.status >= 400) return data({ error: res.data?.message ?? "حصلت مشكلة.", message: null, codes: null }, { status: 400, headers });
    return data({ error: null, message: null, codes: res.data?.recoveryCodes ?? [] }, { headers });
  }
  if (intent === "disable") {
    const res = await adminCall<ActionMessage>(request, "POST", "/api/v1/admin/security/disable", { password: String(form.get("password") ?? "").slice(0, 200), code });
    if (res.status >= 400) return data({ error: res.data?.message ?? "حصلت مشكلة.", message: null, codes: null }, { status: 400 });
    return { error: null, message: res.data?.message ?? "", codes: null };
  }
  throw data("Bad Request", { status: 400 });
}

export function meta({ matches, location }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({ ...root, location, title: "الأمان", noIndex: true });
}

export default function AdminSecurityPage({ loaderData: d }: Route.ComponentProps) {
  const result = useActionData<typeof action>();
  return (
    <div className="page">
      <AdminNav current="security" />
      {result?.message && (
        <div className="notice notice-ok" role="status">
          {result.message}
        </div>
      )}
      {result?.error && (
        <div className="notice notice-err" role="alert">
          {result.error}
        </div>
      )}

      {result?.codes && result.codes.length > 0 && (
        <section className="card pad stack">
          <h2>أكواد الاسترجاع</h2>
          <div className="notice notice-ok" role="status">
            التحقق بخطوتين اشتغل. احفظ الأكواد دي دلوقتي في مكان آمن (مدير كلمات سر أو ورقة). مش هتظهر تاني.
          </div>
          <p className="muted small">لو ضاع التليفون، كل كود بيدخّلك مرة واحدة.</p>
          <ul className="ltr" style={{ columns: 2, fontFamily: "monospace", fontSize: "1.1rem" }}>
            {result.codes.map((c) => (
              <li key={c}>
                <code className="recovery">{c}</code>
              </li>
            ))}
          </ul>
        </section>
      )}

      {d.enabled ? (
        <>
          <section className="card pad stack">
            <h2>
              التحقق بخطوتين <span className="badge badge-owner">شغّال</span>
            </h2>
            <p className="muted small">
              أكواد الاسترجاع المتبقية: <b>{d.recoveryLeft}</b> من {d.recoveryTotal}.
            </p>
          </section>
          <section className="card pad stack">
            <h2>إيقاف التحقق بخطوتين</h2>
            <p className="muted small">محتاج كلمة السر وكود حالي من التطبيق.</p>
            <Form method="post" className="stack" onSubmit={(e) => !window.confirm("توقف التحقق بخطوتين؟") && e.preventDefault()}>
              <input type="hidden" name="intent" value="disable" />
              <label className="field">
                كلمة السر
                <input className="input ltr" type="password" name="password" autoComplete="current-password" required />
              </label>
              <label className="field">
                كود التطبيق
                <input className="input ltr" name="code" inputMode="numeric" autoComplete="one-time-code" required maxLength={10} />
              </label>
              <button className="btn btn-danger btn-sm">إيقاف</button>
            </Form>
          </section>
        </>
      ) : (
        <section className="card pad stack">
          <h2>تشغيل التحقق بخطوتين</h2>
          <p className="muted small">
            بعد كلمة السر هيطلب كود من تطبيق على تليفونك (Google Authenticator أو Microsoft Authenticator أو غيرهم). لو حد عرف كلمة السر لوحدها مش هيدخل.
          </p>
          <ol className="muted small">
            <li>افتح التطبيق واختار إضافة حساب ثم مسح رمز QR.</li>
            <li>لو مش قادر تمسح، اكتب المفتاح ده بإيدك (نوع: مبني على الوقت).</li>
            <li>اكتب أول كود ظاهر في التطبيق واضغط تفعيل.</li>
          </ol>
          {d.qrUri && (
            <img src={d.qrUri} alt="رمز QR لتطبيق المصادقة" width={200} height={200} style={{ alignSelf: "center", background: "#fff", padding: 8, borderRadius: 8 }} />
          )}
          <p className="ltr" style={{ textAlign: "center" }}>
            <code id="shared-key" style={{ fontSize: "1.1rem", wordBreak: "break-all" }}>
              {d.sharedKey}
            </code>
          </p>
          <Form method="post" className="inline-form">
            <input type="hidden" name="intent" value="enable" />
            <label className="sr-only" htmlFor="code">
              الكود
            </label>
            <input className="input ltr" id="code" name="code" inputMode="numeric" autoComplete="one-time-code" required maxLength={10} placeholder="123456" style={{ flex: "1 1 160px" }} />
            <button className="btn btn-primary btn-sm">تفعيل</button>
          </Form>
        </section>
      )}
    </div>
  );
}
