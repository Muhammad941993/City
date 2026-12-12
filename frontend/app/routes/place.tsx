// /places/:id — one place: phone, WhatsApp, map, share, photos, opening hours (port of Places/Details.cshtml).
// The "report a mistake / remove my number" form comes with the public forms step of Phase 3.
import { Link, useSearchParams } from "react-router";
import type { Route } from "./+types/place";
import type { RouteHandle } from "~/root";
import { Icon } from "~/components/Icon";
import { ShareButton } from "~/components/ShareButton";
import { apiGet } from "~/lib/api.server";
import { pageMeta } from "~/lib/meta";
import type { PlaceDetail } from "~/lib/types";

export const handle: RouteHandle = { nav: "directory", bodyClass: "has-contact-bar" };

export async function loader({ request, params }: Route.LoaderArgs) {
  if (!/^\d+$/.test(params.id)) throw new Response("Not Found", { status: 404 });
  return apiGet<PlaceDetail>(request, `/api/v1/places/${params.id}`);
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
    ogImage: d.images[0]?.url,
    jsonLd: d.jsonLd,
  });
}

export default function Place({ loaderData: d }: Route.ComponentProps) {
  const [params] = useSearchParams(); // same on the server and in the browser
  return <PlaceView d={d} message={messageFor(params)} />;
}

/** Thank-you text after a report (?reported=true) or a removal request (?removal=true). */
function messageFor(q: URLSearchParams): string | null {
  if (q.get("removal") === "true") return "وصلنا طلب حذف الرقم. بنراجعه بأولوية وبنشيل الرقم لو الطلب سليم.";
  if (q.get("reported") === "true") return "شكراً! وصلنا البلاغ وهنراجع البيانات.";
  return null;
}

function PlaceView({ d, message }: { d: PlaceDetail; message: string | null }) {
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
                <img key={img.url} src={img.url} alt={`صورة ${p.name}`} loading="lazy" decoding="async" />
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
