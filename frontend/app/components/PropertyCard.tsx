import { Link } from "react-router";
import { photoUrl } from "~/lib/api";
import type { PropertyCard as Property } from "~/lib/types";
import { FROM_LIST } from "./BackLink";
import { Icon } from "./Icon";

/** A property listing in a list (port of _PropertyCard.cshtml). */
export function PropertyCard({ property: p }: { property: Property }) {
  const url = `/properties/${p.id}`;
  const wanted = p.kind === "Wanted";
  return (
    <article className="card prop-card">
      <Link className="media" to={url} state={FROM_LIST} tabIndex={-1} aria-hidden="true">
        {p.thumbUrl ? (
          <img src={photoUrl(p.thumbUrl)} alt="" loading="lazy" decoding="async" width={480} height={360} />
        ) : (
          <span className="placeholder-img">
            <Icon name="building" size={56} stroke={1.3} />
            <span>{wanted ? "طلب عقار" : "لا توجد صور"}</span>
          </span>
        )}
        <span className="badges">
          {wanted && <span className="badge badge-verified">{p.purposeText}</span>}
          {p.isClosed && <span className="badge badge-closed">{p.closedText}</span>}
          {p.isFeatured && !p.isClosed && <span className="badge badge-featured">مميز</span>}
        </span>
      </Link>
      <Link className="body" to={url} state={FROM_LIST}>
        <span className="price">{p.priceText}</span>
        <span>{p.title}</span>
        <span className="muted small">
          {p.area} · {p.ago}
        </span>
        <span className="row wrap-row" style={{ gap: 6, marginTop: 4 }}>
          {!wanted && <span className={`badge ${p.advertiser === "Owner" ? "badge-owner" : "badge-broker"}`}>{p.advertiserText}</span>}
          {p.isVerified && (
            <span className="badge badge-verified">
              <Icon name="check" size={13} stroke={3.4} /> موثّق
            </span>
          )}
        </span>
      </Link>
      {!p.isClosed && (
        <div className="actions">
          <a className="btn btn-call btn-sm" href={p.telLink}>
            <Icon name="phone" size={18} stroke={2.2} /> اتصل
          </a>
          {p.whatsAppLink && (
            <a className="btn btn-wa btn-sm" href={p.whatsAppLink} target="_blank" rel="noopener">
              <Icon name="whatsapp" size={18} /> واتساب
            </a>
          )}
        </div>
      )}
    </article>
  );
}
