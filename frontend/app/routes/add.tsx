// /add — pick what to add: a property or a place (port of Pages/Add.cshtml).
import { Link } from "react-router";
import type { Route } from "./+types/add";
import type { RouteHandle } from "~/root";
import { Icon } from "~/components/Icon";
import { pageMeta } from "~/lib/meta";

export const handle: RouteHandle = { nav: "add" };

export function meta({ matches, location }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({ ...root, location, title: "أضف إعلانك" });
}

export default function Add({ matches }: Route.ComponentProps) {
  const propertiesOn = matches[0].loaderData.site.features.properties;
  return (
    <div className="page narrow" style={{ margin: "0 auto" }}>
      <h1>عايز تضيف إيه؟</h1>
      <p className="muted">الإضافة مجانية ومن غير تسجيل. بنراجع كل إعلان قبل ما يظهر.</p>
      {propertiesOn && (
        <Link className="card pad row" to="/properties/add" style={{ textDecoration: "none", color: "inherit" }}>
          <span className="cat-icon" style={{ background: "var(--primary-soft)", color: "var(--primary)" }}>
            <Icon name="building" size={30} />
          </span>
          <span style={{ flex: "1 1 auto" }}>
            <b style={{ fontSize: 19 }}>عقار للبيع أو الإيجار</b>
            <br />
            <span className="muted small">شقة، بيت، أرض، محل، مخزن</span>
          </span>
          <Icon name="back" size={20} />
        </Link>
      )}
      <Link className="card pad row" to="/places/add" style={{ textDecoration: "none", color: "inherit" }}>
        <span className="cat-icon" style={{ background: "var(--amber-soft)", color: "var(--amber-text)" }}>
          <Icon name="store" size={30} />
        </span>
        <span style={{ flex: "1 1 auto" }}>
          <b style={{ fontSize: 19 }}>محل أو خدمة في الدليل</b>
          <br />
          <span className="muted small">صيدلية، دكتور، حرفي، مطعم…</span>
        </span>
        <Icon name="back" size={20} />
      </Link>
    </div>
  );
}
