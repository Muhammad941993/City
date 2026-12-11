import type { PlaceCard } from "~/lib/types";

/** Emergency numbers box (port of _Emergency.cshtml). Shows nothing when there are none. */
export function Emergency({ places }: { places: PlaceCard[] }) {
  if (places.length === 0) return null;
  return (
    <section className="card pad stack" aria-labelledby="emergency-title">
      <h2 id="emergency-title" style={{ color: "#A52D2D" }}>
        أرقام الطوارئ
      </h2>
      <div className="emergency">
        {places.map((p) => (
          <a key={p.id} href={p.telLink}>
            <span>{p.name}</span>
            <span className="num">{p.phone}</span>
          </a>
        ))}
      </div>
    </section>
  );
}
