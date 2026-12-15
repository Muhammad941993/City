import { Form, Link, useRouteLoaderData } from "react-router";
import { Icon } from "./Icon";

/** The admin menu (port of Admin/_AdminNav.cshtml). Pages are added here as they are ported (decision 036). */
export function AdminNav({ current }: { current: string }) {
  const root = useRouteLoaderData("root") as { site: { features: { properties: boolean; suggestions: boolean } } } | undefined;
  const items: [string, string, string][] = [["queue", "/admin", "المراجعة"]];
  if (root?.site.features.properties) items.push(["properties", "/admin/properties", "العقارات"]);
  items.push(["places", "/admin/places", "المحلات والخدمات"]);
  if (root?.site.features.suggestions) items.push(["suggestions", "/admin/suggestions", "الاقتراحات"]);
  items.push(
    ["import", "/admin/import", "استيراد"],
    ["taxonomy", "/admin/taxonomy", "التصنيفات والمناطق"],
    ["settings", "/admin/settings", "الإعدادات"],
    ["security", "/admin/security", "الأمان"],
    ["log", "/admin/log", "السجل"],
  );
  return (
    <nav className="chips card" style={{ padding: 8 }} aria-label="لوحة التحكم">
      {items.map(([key, to, label]) => (
        <Link key={key} className="chip" to={to} aria-current={current === key ? "true" : undefined}>
          {label}
        </Link>
      ))}
      <Form method="post" action="/admin/logout" style={{ marginInlineStart: "auto" }}>
        <button className="chip" type="submit" style={{ border: 0, font: "inherit", cursor: "pointer" }}>
          <Icon name="logout" size={18} /> خروج
        </button>
      </Form>
    </nav>
  );
}
