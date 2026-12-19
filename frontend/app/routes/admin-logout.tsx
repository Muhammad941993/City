// POST /admin/logout — ends the session (the API clears the cookie; it is passed on to the browser).
import { redirect } from "react-router";
import type { Route } from "./+types/admin-logout";
import { adminCall } from "~/lib/api";

export async function clientAction({ request }: Route.ActionArgs) {
  await adminCall(request, "POST", "/api/v1/admin/logout", undefined, { allowAnonymous: true });
  return redirect("/");
}

// Opening this address by hand does nothing.
export function clientLoader() {
  return redirect("/admin");
}
