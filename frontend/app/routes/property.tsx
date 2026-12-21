// /properties/:id — one listing: photos, price, facts, contact, share, similar listings (port of Properties/Details.cshtml).
import { Link, useSearchParams } from "react-router";
import type { Route } from "./+types/property";
import type { RouteHandle } from "~/root";
import { Icon } from "~/components/Icon";
import { ReportForm } from "~/components/ReportForm";
import { PropertyCard } from "~/components/PropertyCard";
import { ShareButton } from "~/components/ShareButton";
import { apiGet, photoUrl } from "~/lib/api";
import { submitJson } from "~/lib/forms";
import { pageMeta } from "~/lib/meta";
import type { PropertyDetail } from "~/lib/types";

export const handle: RouteHandle = { nav: "properties" };

export async function clientLoader({ request, params }: Route.LoaderArgs) {
  if (!/^\d+$/.test(params.id)) throw new Response("Not Found", { status: 404 });
  return apiGet<PropertyDetail>(request, `/api/v1/properties/${params.id}`);
}

/** The "report a problem" form of this page; the API checks it and saves the report. */
export async function clientAction({ request, params }: Route.ActionArgs) {
  if (!/^\d+$/.test(params.id)) throw new Response("Not Found", { status: 404 });
  const form = await request.formData();
  return submitJson(
    request,
    `/api/v1/properties/${params.id}/report`,
    { message: String(form.get("message") ?? "").slice(0, 500), removal: false, turnstileToken: String(form.get("cf-turnstile-response") ?? "") },
    `/properties/${params.id}?reported=true`,
  );
}

export function meta({ matches, location, loaderData: d }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root || !d) return [];
  const p = d.card;
  return pageMeta({
    ...root,
    location,
    title: `${p.title} في ${p.area} — ${p.priceText}`,
    description:
      `${p.title}، ${p.area}، ${root.site.cityName}. السعر ${p.priceText}. المعلن: ${p.advertiserText}.` +
      (d.description ? ` ${d.description.slice(0, 140)}` : ""),
    canonicalPath: `/properties/${p.id}`,
    noIndex: p.kind === "Wanted", // requests are short-lived and thin: not for search engines
    ogImage: d.images[0] ? photoUrl(d.images[0].url) : undefined,
  });
}

/** Thank-you text after a report (?reported=true) or when a listing was just submitted. */
function messageFor(q: URLSearchParams): string | null {
  return q.get("reported") === "true" ? "شكراً! وصلنا البلاغ وهنراجع الإعلان." : null;
}

export default function Property({ loaderData: d, actionData, matches }: Route.ComponentProps) {
  const [params] = useSearchParams();
  const message = messageFor(params);
  const site = matches[0].loaderData.site;
  const p = d.card;
  const closed = p.isClosed;
  const wanted = p.kind === "Wanted";
  const images = d.images;
  // Back to the list the visitor came from: the same tab (sale/rent) and the same kind (offers/wanted).
  const backFilters = [p.purpose === "Rent" && "purpose=Rent", wanted && "kind=Wanted"].filter(Boolean);
  const backLink = "/properties" + (backFilters.length ? `?${backFilters.join("&")}` : "");

  return (
    <>
      <div className="page">
        <div className="row">
          <Link
            className="icon-btn"
            to={backLink}
            aria-label="رجوع للعقارات"
          >
            <Icon name="back" size={22} stroke={2.4} />
          </Link>
          <span className="muted">{wanted ? p.purposeText : `عقارات ${p.purposeText}`}</span>
        </div>

        {message && (
          <div className="notice notice-ok" role="status">
            {message}
          </div>
        )}
        {closed && <div className="notice notice-err">{p.closedText} — {wanted ? "الطلب ده اتقفل." : "الإعلان ده مبقاش متاح."}</div>}

        <div className="two-col">
          <div className="stack">
            {images.length > 0 ? (
              <>
                <div className="gallery" tabIndex={0} aria-label="صور العقار">
                  {images.map((img, i) => (
                    <img
                      key={img.url}
                      src={photoUrl(img.url)}
                      alt={`صورة ${i + 1} من ${images.length}`}
                      loading={i === 0 ? "eager" : "lazy"}
                      decoding="async"
                    />
                  ))}
                </div>
                {images.length > 1 && <div className="gallery-count">{images.length} صور — اسحب للتنقل</div>}
              </>
            ) : (
              <div className="gallery">
                <span className="placeholder-img" style={{ color: "#8A8D91" }}>
                  <Icon name="building" size={80} stroke={1.3} />
                  <span>لا توجد صور</span>
                </span>
              </div>
            )}

            <section className="card pad stack">
              <div className="price" style={{ fontSize: 30, fontWeight: 700 }}>
                {p.priceText}
              </div>
              <h1>{p.title}</h1>
              <div className="muted">
                {p.area}، {site.cityName} · نُشر {p.ago}
              </div>
              <div className="row wrap-row" style={{ gap: 6 }}>
                {wanted ? (
                  <span className="badge badge-verified">{p.purposeText}</span>
                ) : (
                  <span className={`badge ${p.advertiser === "Owner" ? "badge-owner" : "badge-broker"}`}>{p.advertiserText}</span>
                )}
                {p.isVerified && (
                  <span className="badge badge-verified">
                    <Icon name="check" size={13} stroke={3.4} /> موثّق
                  </span>
                )}
                {p.isFeatured && <span className="badge badge-featured">مميز</span>}
              </div>
              <div className="facts">
                <Fact k={wanted ? "أقل مساحة" : "المساحة"} v={`${p.size} متر`} />
                {p.rooms != null && <Fact k="الغرف" v={p.rooms} />}
                {d.bathrooms != null && <Fact k="الحمامات" v={d.bathrooms} />}
                {d.floor != null && <Fact k="الدور" v={d.floor === 0 ? "أرضي" : d.floor} />}
                {d.finishingText && <Fact k="التشطيب" v={d.finishingText} />}
                <Fact k="النوع" v={p.typeText} />
              </div>
            </section>

            {d.description && (
              <section className="card pad stack">
                <h2>{wanted ? "تفاصيل الطلب" : "وصف العقار"}</h2>
                <p style={{ whiteSpace: "pre-line" }}>{d.description}</p>
              </section>
            )}
            {d.mapUrl && (
              <a className="btn" href={d.mapUrl} target="_blank" rel="noopener">
                <Icon name="map" size={20} /> فين العقار؟ افتح الخريطة
              </a>
            )}
          </div>

          <aside className="stack sticky">
            <section className="card pad stack">
              <div className="row">
                <span className="avatar">{d.advertiserName.slice(0, 1)}</span>
                <div>
                  <div style={{ fontWeight: 700 }}>{d.advertiserName}</div>
                  <div className="muted small">
                    {p.advertiserText}
                    {p.isVerified ? " · تم التأكد من الإعلان" : ""}
                  </div>
                </div>
              </div>
              {!closed && (
                <>
                  {d.whatsAppLink && (
                    <a className="btn btn-call btn-block" href={d.whatsAppLink} target="_blank" rel="noopener">
                      <Icon name="whatsapp" size={20} /> كلمه على واتساب
                    </a>
                  )}
                  <a className="btn btn-wa btn-block" href={d.telLink}>
                    <Icon name="phone" size={20} stroke={2.2} /> اتصل <span className="ltr">{d.phoneDisplay}</span>
                  </a>
                </>
              )}
              <ShareButton title={`${p.title} — ${p.priceText}`} />
            </section>
            <div className="notice">انتبه: عاين العقار بنفسك وتأكد من الأوراق قبل ما تدفع أي مبلغ.</div>
            <ReportForm kind="property" siteKey={site.turnstileSiteKey} result={actionData} />
          </aside>
        </div>

        {d.similar.length > 0 && (
          <section className="stack" aria-labelledby="similar-title">
            <div className="section-title">
              <h2 id="similar-title">عقارات مشابهة</h2>
            </div>
            <div className="prop-scroll">
              {d.similar.map((s) => (
                <PropertyCard key={s.id} property={s} />
              ))}
            </div>
          </section>
        )}
      </div>

      {!closed && (
        <div className="contact-bar">
          {d.whatsAppLink && (
            <a className="btn btn-call" href={d.whatsAppLink} target="_blank" rel="noopener">
              <Icon name="whatsapp" size={20} /> واتساب
            </a>
          )}
          <a className="btn btn-wa" href={d.telLink}>
            <Icon name="phone" size={20} stroke={2.2} /> اتصل
          </a>
        </div>
      )}
    </>
  );
}

function Fact({ k, v }: { k: string; v: React.ReactNode }) {
  return (
    <div className="fact">
      <div className="k">{k}</div>
      <div className="v">{v}</div>
    </div>
  );
}
