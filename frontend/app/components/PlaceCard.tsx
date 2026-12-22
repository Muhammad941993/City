import { Link } from "react-router";
import { photoUrl } from "~/lib/api";
import type { PlaceCard as Place } from "~/lib/types";
import { FROM_LIST } from "./BackLink";
import { Icon } from "./Icon";

/** A place in a list (port of _PlaceCard.cshtml). The top part opens the place page; call buttons stay one tap away. */
export function PlaceCard({ place: p }: { place: Place }) {
  return (
    <article className="card place-card">
      <Link className="place-head" to={`/places/${p.id}`} state={FROM_LIST}>
        <span className="avatar" style={{ background: p.tone.bg, color: p.tone.fg }}>
          {p.thumbUrl ? <img src={photoUrl(p.thumbUrl)} alt="" loading="lazy" width={48} height={48} /> : p.name.slice(0, 1)}
        </span>
        <span className="place-info">
          <span className="place-name">
            {p.name}
            {p.isVerified && (
              <span className="badge badge-verified">
                <Icon name="check" size={13} stroke={3.4} /> موثّق
              </span>
            )}
          </span>
          <span className="place-meta">
            {p.category} · {p.area}
          </span>
          {p.openState === "open" ? (
            <span className="place-status open">مفتوح دلوقتي</span>
          ) : p.openState === "closed" ? (
            <span className="place-status closed">مقفول دلوقتي</span>
          ) : (
            p.hours && <span className="place-meta">{p.hours}</span>
          )}
        </span>
        <span className="place-chev" aria-hidden="true">
          <Icon name="back" size={20} />
        </span>
      </Link>
      <div className="place-contact">
        <span className="phone-big">{p.phoneDisplay}</span>
        <span className="place-actions">
          <a className="btn btn-call" href={p.telLink}>
            <Icon name="phone" size={20} stroke={2.2} /> اتصل
          </a>
          {p.whatsAppLink && (
            <a className="btn btn-wa btn-wa-compact" href={p.whatsAppLink} target="_blank" rel="noopener">
              <Icon name="whatsapp" size={22} />
              <span className="wa-text">واتساب</span>
            </a>
          )}
        </span>
      </div>
    </article>
  );
}
