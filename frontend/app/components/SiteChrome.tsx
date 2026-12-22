// Header, footer and phone bottom bar shared by every page (port of _Layout.cshtml).
import { Form, Link, useSearchParams } from "react-router";
import { bottomNav, isTiered, navItems } from "~/lib/nav";
import type { SiteInfo } from "~/lib/types";
import { Icon } from "./Icon";
import { InstallMenuItem, useCanInstall } from "./Install";

type Props = { site: SiteInfo; nav: string | undefined };

const current = (nav: string | undefined, key: string) => (nav === key ? "page" : undefined);

export function SiteHeader({ site, nav }: Props) {
  const items = navItems(site.features);
  const tiered = isTiered(items);
  const canInstall = useCanInstall();
  const [params] = useSearchParams();

  return (
    <header className="site-header">
      <div className="wrap">
        <Link className="logo" to="/">
          <span className="logo-mark">
            <Icon name="pin" size={22} stroke={2.2} />
          </span>
          {site.siteName}
        </Link>
        <Form className="header-search" action="/search" method="get" role="search">
          <label className="search-box">
            <Icon name="search" size={20} stroke={2.2} />
            <span className="sr-only">بحث</span>
            <input
              type="search"
              name="q"
              placeholder={site.features.properties ? "ابحث عن عقار أو رقم…" : "ابحث عن رقم أو محل…"}
              defaultValue={params.get("q") ?? ""}
            />
          </label>
        </Form>
        <nav className="header-nav" aria-label="القائمة">
          {/* Top menu: 2 items always; the next 2 only on wide screens ("tw"); everything else in the More menu,
              which also holds the install button. */}
          {items
            .filter((_, n) => n < 4 || !tiered)
            .map((i, n) => (
              <Link key={i.key} to={i.href} className={tiered && n >= 2 ? "tw" : undefined} aria-current={current(nav, i.key)}>
                {i.top}
              </Link>
            ))}
          {(tiered || canInstall) && (
            <details className={`more${items.length > 4 || canInstall ? "" : " more-narrow"}`}>
              <summary aria-current={items.slice(4).some((i) => i.key === nav) ? "page" : undefined}>
                المزيد <Icon name="back" size={14} stroke={3} />
              </summary>
              <div className="more-menu">
                {(tiered ? items.slice(2) : []).map((i, n) => (
                  <Link key={i.key} to={i.href} className={n + 2 < 4 ? "mw" : undefined} aria-current={current(nav, i.key)}>
                    {i.top}
                  </Link>
                ))}
                {canInstall && <InstallMenuItem />}
              </div>
            </details>
          )}
        </nav>
        <span className="spacer"></span>
        <Link className="btn btn-primary header-cta" to="/add">
          <Icon name="plus" size={20} stroke={2.4} /> أضف إعلانك
        </Link>
        <Link className="icon-btn mobile-only" to="/search" aria-label="بحث">
          <Icon name="search" size={22} stroke={2.2} />
        </Link>
      </div>
    </header>
  );
}

export function SiteFooter({ site }: { site: SiteInfo }) {
  return (
    <footer className="site-footer">
      {site.siteName} · <Link to="/about">عن الموقع</Link>
      {site.whatsApp && (
        <>
          {" "}
          · <Link to="/about#contact">تواصل معنا</Link>
        </>
      )}{" "}
      · <Link to="/policy">سياسة النشر</Link>
    </footer>
  );
}

export function BottomNav({ site, nav }: Props) {
  const canInstall = useCanInstall();
  const { visible, more } = bottomNav(navItems(site.features), canInstall);
  const hasMore = more.length > 0 || canInstall;
  const tabs = visible.length + (hasMore ? 1 : 0) + 1;
  return (
    <nav className="bottom-nav" aria-label="التنقل" style={{ "--tabs": tabs } as React.CSSProperties}>
      {visible.map((i) => (
        <Link key={i.key} to={i.href} aria-current={current(nav, i.key)}>
          <Icon name={i.icon} size={26} />
          {i.bottom}
        </Link>
      ))}
      {hasMore && (
        <details className="more">
          <summary aria-current={more.some((i) => i.key === nav) ? "page" : undefined}>
            <Icon name="grid" size={26} />
            المزيد
          </summary>
          <div className="more-menu">
            {more.map((i) => (
              <Link key={i.key} to={i.href} aria-current={current(nav, i.key)}>
                <Icon name={i.icon} size={22} />
                {i.top}
              </Link>
            ))}
            {canInstall && <InstallMenuItem />}
          </div>
        </details>
      )}
      <Link to="/add" className="add-tab" aria-current={current(nav, "add")}>
        <span className="dot">
          <Icon name="plus" size={22} stroke={2.6} />
        </span>
        أضف إعلان
      </Link>
    </nav>
  );
}
