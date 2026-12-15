// /submitted — "we got it" after adding a place or a property (port of Pages/Submitted.cshtml).
import { Link, useSearchParams } from "react-router";
import type { Route } from "./+types/submitted";
import { Icon } from "~/components/Icon";
import { pageMeta } from "~/lib/meta";

export function meta({ matches, location }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({ ...root, location, title: "وصلنا إعلانك", noIndex: true });
}

export default function Submitted() {
  const [params] = useSearchParams();
  const isPlace = params.get("kind") === "place";
  return (
    <div className="page narrow" style={{ margin: "0 auto" }}>
      <section className="card pad stack" style={{ textAlign: "center", alignItems: "center", padding: "32px 16px" }}>
        <span className="cat-icon" style={{ width: 72, height: 72, borderRadius: "50%", background: "var(--green-soft)", color: "var(--green)" }}>
          <Icon name="check" size={40} stroke={3} />
        </span>
        <h1>{isPlace ? "وصلتنا البيانات" : "وصلنا إعلانك"}</h1>
        <p>إعلانك قيد المراجعة وهنتواصل معاك على واتساب في أقرب وقت، وبعدها بيظهر على الموقع.</p>
        <Link className="btn btn-primary" to="/">
          رجوع للرئيسية
        </Link>
      </section>
    </div>
  );
}
