// POST /admin/logout — ends the session (the API clears the cookie; it is passed on to the browser).
import { redirect } from "react-router";
import type { Route } from "./+types/admin-logout";
import { adminCall, withCookies } from "~/lib/api.server";

export async function action({ request }: Route.ActionArgs) {
  const res = await adminCall(request, "POST", "/api/v1/admin/logout", undefined, { allowAnonymous: true });
  return redirect("/", { headers: withCookies(res.setCookies) });
}

// Opening this address by hand does nothing.
export function loader() {
  return redirect("/admin");
}
