import { Link } from "react-router";

/** "السابق · 2 / 5 · التالي". `link(n)` builds the address of page n. Shows nothing for a single page. */
export function Pager({ page, pages, link }: { page: number; pages: number; link: (page: number) => string }) {
  if (pages <= 1) return null;
  return (
    <nav className="pager" aria-label="الصفحات">
      {page > 1 && (
        <Link className="btn" to={link(page - 1)}>
          السابق
        </Link>
      )}
      <span className="btn btn-ghost" aria-current="page">
        {page} / {pages}
      </span>
      {page < pages && (
        <Link className="btn" to={link(page + 1)}>
          التالي
        </Link>
      )}
    </nav>
  );
}
