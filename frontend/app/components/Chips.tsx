import { useEffect, useRef } from "react";

/**
 * A sideways-scrolling row of chips. Makes sure the selected chip (aria-current="true") is visible instead of
 * cut off at the edge, also after web fonts load and change the widths (was revealCurrentChips in site.js).
 */
export function Chips({ label, children }: { label?: string; children: React.ReactNode }) {
  const row = useRef<HTMLElement>(null);

  useEffect(() => {
    const reveal = () => {
      const r = row.current;
      const chip = r?.querySelector<HTMLElement>('[aria-current="true"]');
      if (!r || !chip) return;
      const rowBox = r.getBoundingClientRect();
      const box = chip.getBoundingClientRect();
      if (box.left < rowBox.left || box.right > rowBox.right) chip.scrollIntoView({ inline: "center", block: "nearest" });
    };
    reveal();
    document.fonts?.ready.then(reveal);
  });

  return label ? (
    <nav className="chips" aria-label={label} ref={row}>
      {children}
    </nav>
  ) : (
    <div className="chips" ref={row as React.RefObject<HTMLDivElement>}>
      {children}
    </div>
  );
}
