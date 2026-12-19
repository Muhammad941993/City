// /places/:id — one place: phone, WhatsApp, map, share, photos, opening hours (port of Places/Details.cshtml).
import { Link, useSearchParams } from "react-router";
import type { Route } from "./+types/place";
import type { RouteHandle } from "~/root";
import { Icon } from "~/components/Icon";
import { ReportForm } from "~/components/ReportForm";
import { ShareButton } from "~/components/ShareButton";
import { apiGet, photoUrl } from "~/lib/api";
import { submitJson } from "~/lib/forms";
import { pageMeta } from "~/lib/meta";
import type { FormErrors } from "~/lib/forms";
import type { PlaceDetail } from "~/lib/types";

export const handle: RouteHandle = { nav: "directory", bodyClass: "has-contact-bar" };

export async function clientLoader({ request, params }: Route.LoaderArgs) {
  if (!/^\d+$/.test(params.id)) throw new Response("Not Found", { status: 404 });
  return apiGet<PlaceDetail>(request, `/api/v1/places/${params.id}`);
}

/** The report / «remove my number» form of this page; the API checks it and saves the report. */
export async function clientAction({ request, params }: Route.ActionArgs) {
  if (!/^\d+$/.test(params.id)) throw new Response("Not Found", { status: 404 });
  const form = await request.formData();
  const removal = form.get("intent") === "remove";
  return submitJson(
    request,
    `/api/v1/places/${params.id}/report`,
    { message: String(form.get("message") ?? "").slice(0, 500), removal, turnstileToken: String(form.get("cf-turnstile-response") ?? "") },
    `/places/${params.id}?${removal ? "removal" : "reported"}=true`,
  );
}

export function meta({ matches, location, loaderData: d }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root || !d) return [];
  const p = d.card;
  return pageMeta({
    ...root,
    location,
    title: `${p.name} — ${p.category}`,
    description: `${p.name}، ${p.category} في ${p.area}. رقم التليفون ${p.phone}.` + (d.description ? ` ${d.description}` : ""),
    // The address without ?reported=… is the page's real address.
    canonicalPath: `/places/${p.id}`,
    ogImage: d.images[0] ? photoUrl(d.images[0].url) : undefined,
    jsonLd: d.jsonLd,
  });
}

export default function Place({ loaderData: d, actionData, matches }: Route.ComponentProps) {
  const [params] = useSearchParams(); // same on the server and in the browser
  return <PlaceView d={d} message={messageFor(params)} result={actionData} siteKey={matches[0].loaderData.site.turnstileSiteKey} />;
}

/** Thank-you text after a report (?reported=true) or a removal request (?removal=true). */
function messageFor(q: URLSearchParams): string | null {
  if (q.get("removal") === "true") return "وصلنا طلب حذف الرقم. بنراجعه بأولوية وبنشيل الرقم لو الطلب سليم.";
  if (q.get("reported") === "true") return "شكراً! وصلنا البلاغ وهنراجع البيانات.";
  return null;
}

function PlaceView({
  d,
  message,
  result,
  siteKey,
}: {
  d: PlaceDetail;
  message: string | null;
  result?: FormErrors;
  siteKey: string | null | undefined;
}) {
  const p = d.card;
  return (
    <>
      <div className="page narrow" style={{ margin: "0 auto" }}>
        <div className="row">
          <Link className="icon-btn" to={`/directory/${d.categorySlug}`} aria-label="رجوع">
            <Icon name="back" size={22} stroke={2.4} />
          </Link>
          <span className="muted">{d.parentCategory ? `${d.parentCategory} · ${p.category}` : p.category}</span>
        </div>

        {message && (
          <div className="notice notice-ok" role="status">
            {message}
          </div>
        )}

        <section className="card pad stack">
          <h1 className="place-name" style={{ fontSize: 26 }}>
            {p.name}
            {p.isVerified && (
              <span className="badge badge-verified">
                <Icon name="check" size={13} stroke={3.4} /> موثّق
              </span>
            )}
          </h1>
          <div className="muted">
            {p.area}
            {d.address ? `، ${d.address}` : ""}
          </div>
          {d.description && <p>{d.description}</p>}
          <div className="phone-big" style={{ fontSize: 28 }}>
            {p.phoneDisplay}
          </div>
          <div className="actions">
            <a className="btn btn-call" href={p.telLink}>
              <Icon name="phone" size={20} stroke={2.2} /> اتصل
            </a>
            {p.whatsAppLink && (
              <a className="btn btn-wa" href={p.whatsAppLink} target="_blank" rel="noopener">
                <Icon name="whatsapp" size={20} /> واتساب
              </a>
            )}
          </div>
          <div className="actions">
            {d.mapUrl && (
              <a className="btn" href={d.mapUrl} target="_blank" rel="noopener">
                <Icon name="map" size={20} /> افتح الخريطة
              </a>
            )}
            <ShareButton title={p.name} />
          </div>
        </section>

        {d.images.length > 0 && (
          <>
            <div className="gallery" tabIndex={0} aria-label="صور المكان">
              {d.images.map((img) => (
                <img key={img.url} src={photoUrl(img.url)} alt={`صورة ${p.name}`} loading="lazy" decoding="async" />
              ))}
            </div>
            {d.images.length > 1 && <div className="gallery-count">{d.images.length} صور — اسحب للتنقل</div>}
          </>
        )}

        <section className="card pad stack">
          <h2>مواعيد العمل</h2>
          <div className="row">
            <Icon name="clock" size={22} />
            <span>{p.hours ?? "مش متسجلة"}</span>
            {p.openState === "open" && <span className="badge badge-owner">مفتوح دلوقتي</span>}
            {p.openState === "closed" && <span className="badge badge-closed">مقفول دلوقتي</span>}
          </div>
          <div className="muted small">آخر تحديث للبيانات: {d.updatedText}</div>
        </section>

        <ReportForm kind="place" siteKey={siteKey} result={result} editHref={`/places/add?editOf=${p.id}`} />
      </div>

      <div className="contact-bar">
        <a className="btn btn-call" href={p.telLink}>
          <Icon name="phone" size={20} stroke={2.2} /> اتصل
        </a>
        {p.whatsAppLink && (
          <a className="btn btn-wa" href={p.whatsAppLink} target="_blank" rel="noopener">
            <Icon name="whatsapp" size={20} /> واتساب
          </a>
        )}
      </div>
    </>
  );
}
