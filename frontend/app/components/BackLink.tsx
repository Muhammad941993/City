import { Link, useLocation, useNavigate } from "react-router";
import { Icon } from "./Icon";

/** Cards pass this with their link: the page before this one belongs to our site, so "back" can really go back. */
export const FROM_LIST = { fromList: true };

/**
 * The round back button of a detail page. Opened from a list it goes back in history, so the filters, the page number and
 * the scroll position are kept. Opened directly (a shared link, a new tab) there is nothing to go back to: it opens `to`.
 */
export function BackLink({ to, label }: { to: string; label: string }) {
  const location = useLocation();
  const navigate = useNavigate();
  const fromList = (location.state as Partial<typeof FROM_LIST> | null)?.fromList === true;

  return (
    <Link
      className="icon-btn"
      to={to}
      aria-label={label}
      onClick={(e) => {
        // Ctrl/Shift/middle click still opens the list in a new tab.
        if (!fromList || e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
        e.preventDefault();
        navigate(-1);
      }}
    >
      <Icon name="back" size={22} stroke={2.4} />
    </Link>
  );
}
