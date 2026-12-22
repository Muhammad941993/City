import { useNavigation } from "react-router";

/**
 * Thin bar at the top while the next page loads, so a tap on slow mobile data is seen to do something. CSS keeps it
 * invisible for the first moment: a page that opens quickly shows no flash.
 */
export function LoadingBar() {
  const busy = useNavigation().state !== "idle";
  return (
    <div role="status">
      {busy && (
        <div className="loading-bar">
          <span className="sr-only">جاري التحميل…</span>
        </div>
      )}
    </div>
  );
}
