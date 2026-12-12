// /about — what the site is and how to reach the owner (port of Pages/About.cshtml).
import type { Route } from "./+types/about";
import { Icon } from "~/components/Icon";
import { pageMeta } from "~/lib/meta";

export function meta({ matches, location }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({ ...root, location, title: "عن الموقع" });
}

export default function About({ matches }: Route.ComponentProps) {
  const { siteName, cityName, whatsAppLink, features } = matches[0].loaderData.site;
  return (
    <div className="page narrow" style={{ margin: "0 auto" }}>
      <section className="card pad stack">
        <h1>عن {siteName}</h1>
        {features.properties ? (
          <>
            <p>
              موقع واحد بيجمع كل اللي محتاجه أهل {cityName}: أرقام المحلات والخدمات والطوارئ، والعقارات المعروضة للبيع والإيجار بأسعار
              حقيقية وإعلانات بنراجعها قبل ما تظهر.
            </p>
            <p>
              كل إعلان عقار مكتوب عليه بوضوح لو المعلن <b>مالك</b> أو <b>سمسار</b>، وعلامة <b>موثّق</b> معناها إننا عاينّا العقار أو شفنا
              الأوراق.
            </p>
          </>
        ) : (
          <>
            <p>
              موقع واحد بيجمع كل اللي محتاجه أهل {cityName}: أرقام المحلات والخدمات والطوارئ في مكان واحد، وبيانات بنراجعها قبل ما تظهر.
            </p>
            <p>
              علامة <b>موثّق</b> معناها إننا اتأكدنا من بيانات المكان بنفسنا.
            </p>
          </>
        )}
      </section>
      {whatsAppLink && (
        <section className="card pad stack" id="contact">
          <h2>تواصل معنا</h2>
          <p className="muted">عندك سؤال أو عايز تضيف أو تعدّل بيانات؟ كلمنا على واتساب.</p>
          <a className="btn btn-call" href={whatsAppLink} target="_blank" rel="noopener">
            <Icon name="whatsapp" size={20} /> كلمنا على واتساب
          </a>
        </section>
      )}
    </div>
  );
}
