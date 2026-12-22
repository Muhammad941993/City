// The site menu, ported from _Layout.cshtml. One list drives the top menu (desktop) and the bottom bar (phone):
// add a feature's page here and it shows in both. Order matters: "suggestions" stays last.
import type { SiteInfo } from "./types";

export type NavItem = { key: string; href: string; top: string; bottom: string; icon: string };

export function navItems(features: SiteInfo["features"]): NavItem[] {
  const all: (NavItem & { on: boolean })[] = [
    { key: "home", href: "/", top: "الرئيسية", bottom: "الرئيسية", icon: "home", on: true },
    { key: "directory", href: "/directory", top: "أرقام وخدمات", bottom: "الدليل", icon: "phone", on: true },
    { key: "properties", href: "/properties", top: "عقارات", bottom: "العقارات", icon: "building", on: features.properties },
    { key: "suggestions", href: "/suggestions", top: "اقترح ميزة", bottom: "اقتراحات", icon: "flag", on: features.suggestions },
  ];
  return all.filter((i) => i.on).map(({ on: _, ...item }) => item);
}

/** Bottom bar on phones: at most 4 tabs; when there are more, the rest go into a "المزيد" (more) menu.
 * `extra`: the menu also holds something that is not a page (the install button), so it needs a tab in any case. */
export const BOTTOM_MAX = 4;

export function bottomNav(items: NavItem[], extra = false): { visible: NavItem[]; more: NavItem[] } {
  const visible = items.length + (extra ? 1 : 0) > BOTTOM_MAX ? items.slice(0, BOTTOM_MAX - 1) : items;
  return { visible, more: items.slice(visible.length) };
}

/** More than 3 links do not fit in the top menu: then items 3-4 show only on wide screens and a More menu appears. */
export function isTiered(items: NavItem[]): boolean {
  return items.length > 3;
}
