// /admin/taxonomy — directory categories (with icons) and the districts (port of Admin/Taxonomy.cshtml).
import { Form, data, useActionData } from "react-router";
import type { Route } from "./+types/admin-taxonomy";
import { AdminNav } from "~/components/AdminNav";
import { Icon } from "~/components/Icon";
import { adminCall } from "~/lib/api";
import { pageMeta } from "~/lib/meta";
import type { ActionMessage, AdminCategoryRow, AdminTaxonomy } from "~/lib/types";

export async function clientLoader({ request }: Route.LoaderArgs) {
  const res = await adminCall<AdminTaxonomy>(request, "GET", "/api/v1/admin/taxonomy");
  return res.data!;
}

const text = (form: FormData, k: string, max = 100) => String(form.get(k) ?? "").slice(0, max);
const num = (form: FormData, k: string) => {
  const n = Number(form.get(k));
  return Number.isInteger(n) && Math.abs(n) < 1_000_000 ? n : 0;
};
const id = (form: FormData) => {
  const v = String(form.get("id") ?? "");
  if (!/^\d{1,9}$/.test(v)) throw data("Bad Request", { status: 400 });
  return v;
};

export async function clientAction({ request }: Route.ActionArgs) {
  const form = await request.formData();
  const intent = text(form, "intent", 30);
  const base = "/api/v1/admin";
  let res;
  switch (intent) {
    case "addArea":
      res = await adminCall<ActionMessage>(request, "POST", `${base}/areas`, { name: text(form, "name") });
      break;
    case "updateArea":
      res = await adminCall<ActionMessage>(request, "POST", `${base}/areas/${id(form)}`, { name: text(form, "name"), sortOrder: num(form, "sortOrder") });
      break;
    case "deleteArea":
      res = await adminCall<ActionMessage>(request, "POST", `${base}/areas/${id(form)}/delete`);
      break;
    case "addCategory": {
      const parent = String(form.get("parentId") ?? "");
      res = await adminCall<ActionMessage>(request, "POST", `${base}/categories`, {
        name: text(form, "name"),
        parentId: /^\d{1,9}$/.test(parent) ? Number(parent) : null,
        slug: text(form, "slug", 60),
        icon: text(form, "icon", 30),
      });
      break;
    }
    case "updateCategory":
      res = await adminCall<ActionMessage>(request, "POST", `${base}/categories/${id(form)}`, {
        name: text(form, "name"),
        icon: form.has("icon") ? text(form, "icon", 30) : null,
        sortOrder: num(form, "sortOrder"),
      });
      break;
    case "deleteCategory":
      res = await adminCall<ActionMessage>(request, "POST", `${base}/categories/${id(form)}/delete`);
      break;
    default:
      throw data("Bad Request", { status: 400 });
  }
  return { message: res.data?.message ?? "", ok: res.status < 400 };
}

export function meta({ matches, location }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({ ...root, location, title: "التصنيفات والمناطق", noIndex: true });
}

function Small({ intent, id: rowId, label, className = "btn btn-danger btn-sm", confirm }: { intent: string; id: number; label: string; className?: string; confirm: string }) {
  return (
    <Form method="post" preventScrollReset onSubmit={(e) => !window.confirm(confirm) && e.preventDefault()}>
      <input type="hidden" name="intent" value={intent} />
      <input type="hidden" name="id" value={rowId} />
      <button className={className}>{label}</button>
    </Form>
  );
}

export default function AdminTaxonomyPage({ loaderData: d }: Route.ComponentProps) {
  const result = useActionData<typeof clientAction>();
  const tops = d.categories.filter((c) => c.parentId == null);
  const subsOf = (parent: AdminCategoryRow) => d.categories.filter((c) => c.parentId === parent.id);

  return (
    <div className="page">
      <AdminNav current="taxonomy" />
      {result?.message && (
        <div className={`notice ${result.ok ? "notice-ok" : "notice-err"}`} role="status">
          {result.message}
        </div>
      )}

      <div className="two-col">
        <section className="card pad stack">
          <h2>تصنيفات الدليل</h2>
          {tops.map((c) => {
            const subs = subsOf(c);
            return (
              <div className="stack" style={{ gap: 6, borderBottom: "1px solid var(--line)", paddingBottom: 12 }} key={c.id}>
                <Form method="post" className="inline-form" preventScrollReset>
                  <input type="hidden" name="intent" value="updateCategory" />
                  <input type="hidden" name="id" value={c.id} />
                  <span className="cat-icon" style={{ width: 44, height: 44, background: c.tone.bg, color: c.tone.fg }}>
                    <Icon name={c.icon} size={22} />
                  </span>
                  <input className="input" name="name" defaultValue={c.name} aria-label="الاسم" />
                  <select className="input" name="icon" defaultValue={c.icon} aria-label="الأيقونة" style={{ flex: "0 1 150px" }}>
                    {d.icons.map((i) => (
                      <option key={i.key} value={i.key}>
                        {i.label}
                      </option>
                    ))}
                  </select>
                  <input className="input" name="sortOrder" type="number" defaultValue={c.sortOrder} aria-label="الترتيب" style={{ flex: "0 1 80px" }} />
                  <button className="btn btn-sm">حفظ</button>
                  <span className="muted small ltr">/directory/{c.slug}</span>
                </Form>
                {c.hasChildren || c.inUse ? (
                  <span className="muted small">مينفعش يتحذف: {c.hasChildren ? "فيه تصنيفات فرعية" : "فيه أماكن"} — احذفها أو انقلها الأول.</span>
                ) : (
                  <Small intent="deleteCategory" id={c.id} label="حذف التصنيف" confirm={`حذف التصنيف «${c.name}»؟`} />
                )}
                {subs.map((s) => (
                  <div className="inline-form" style={{ paddingInlineStart: 32 }} key={s.id}>
                    <Form method="post" className="inline-form" style={{ flex: "1 1 auto" }} preventScrollReset>
                      <input type="hidden" name="intent" value="updateCategory" />
                      <input type="hidden" name="id" value={s.id} />
                      <input className="input" name="name" defaultValue={s.name} aria-label="الاسم" />
                      <input className="input" name="sortOrder" type="number" defaultValue={s.sortOrder} aria-label="الترتيب" style={{ flex: "0 1 80px" }} />
                      <button className="btn btn-sm">حفظ</button>
                    </Form>
                    {!s.inUse && <Small intent="deleteCategory" id={s.id} label="حذف" confirm={`حذف «${s.name}»؟`} />}
                  </div>
                ))}
                <Form method="post" className="inline-form" style={{ paddingInlineStart: 32 }} preventScrollReset>
                  <input type="hidden" name="intent" value="addCategory" />
                  <input type="hidden" name="parentId" value={c.id} />
                  <input className="input" name="name" placeholder="تصنيف فرعي جديد" aria-label="تصنيف فرعي جديد" required maxLength={100} />
                  <button className="btn btn-sm">إضافة</button>
                </Form>
              </div>
            );
          })}

          <h3>تصنيف رئيسي جديد</h3>
          <Form method="post" className="stack" preventScrollReset>
            <input type="hidden" name="intent" value="addCategory" />
            <div className="inline-form">
              <input className="input" name="name" placeholder="الاسم (مثال: حيوانات أليفة)" aria-label="الاسم" required maxLength={100} />
              <input className="input ltr" name="slug" placeholder="pets" aria-label="الرابط بالإنجليزي" required pattern="[a-z0-9\-]{2,60}" />
            </div>
            <fieldset className="icon-picker">
              <legend className="small muted" style={{ marginBottom: 6 }}>
                اختار الأيقونة
              </legend>
              {d.icons.map((i) => (
                <label key={i.key}>
                  <input type="radio" name="icon" value={i.key} defaultChecked={i.key === "store"} />
                  <span className="cat-icon" style={{ width: 40, height: 40, background: i.tone.bg, color: i.tone.fg }}>
                    <Icon name={i.key} size={22} />
                  </span>
                  {i.label}
                </label>
              ))}
            </fieldset>
            <div>
              <button className="btn btn-primary btn-sm">إضافة التصنيف</button>
            </div>
          </Form>
        </section>

        <section className="card pad stack">
          <h2>المناطق والأحياء</h2>
          {d.areas.map((a) => (
            <div className="inline-form" key={a.id}>
              <Form method="post" className="inline-form" style={{ flex: "1 1 auto" }} preventScrollReset>
                <input type="hidden" name="intent" value="updateArea" />
                <input type="hidden" name="id" value={a.id} />
                <input className="input" name="name" defaultValue={a.name} aria-label="الاسم" />
                <input className="input" name="sortOrder" type="number" defaultValue={a.sortOrder} aria-label="الترتيب" style={{ flex: "0 1 70px" }} />
                <button className="btn btn-sm">حفظ</button>
              </Form>
              {!a.inUse && <Small intent="deleteArea" id={a.id} label="حذف" confirm={`حذف «${a.name}»؟`} />}
            </div>
          ))}
          <Form method="post" className="inline-form" preventScrollReset>
            <input type="hidden" name="intent" value="addArea" />
            <input className="input" name="name" placeholder="منطقة جديدة" aria-label="منطقة جديدة" required maxLength={100} />
            <button className="btn btn-primary btn-sm">إضافة</button>
          </Form>
        </section>
      </div>
    </div>
  );
}
