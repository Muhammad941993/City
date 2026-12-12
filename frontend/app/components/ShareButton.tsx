import { useState } from "react";
import { Icon } from "./Icon";

/** Share: the phone's share sheet when there is one, otherwise copy the link, otherwise WhatsApp (was in site.js). */
export function ShareButton({ title }: { title: string }) {
  const [copied, setCopied] = useState(false);

  async function share() {
    const url = location.href.split("?")[0];
    if (navigator.share) {
      await navigator.share({ title, url }).catch(() => {});
    } else if (navigator.clipboard) {
      await navigator.clipboard.writeText(url);
      setCopied(true);
      setTimeout(() => setCopied(false), 2000);
    } else {
      window.open("https://wa.me/?text=" + encodeURIComponent(`${title} ${url}`), "_blank");
    }
  }

  return (
    <button className="btn" type="button" onClick={share}>
      {copied ? (
        "اتنسخ اللينك ✓"
      ) : (
        <>
          <Icon name="share" size={20} /> مشاركة
        </>
      )}
    </button>
  );
}
