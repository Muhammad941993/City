// /admin/import/template — downloads the CSV template (a resource route: no page, just a file).
import type { Route } from "./+types/admin-import-template";
import { adminCall } from "~/lib/api.server";
import type { ImportTemplate } from "~/lib/types";

export async function loader({ request }: Route.LoaderArgs) {
  const res = await adminCall<ImportTemplate>(request, "GET", "/api/v1/admin/import/template");
  return new Response(res.data!.content, {
    headers: {
      "Content-Type": "text/csv; charset=utf-8",
      "Content-Disposition": `attachment; filename="${res.data!.fileName}"`,
      "Cache-Control": "no-store",
    },
  });
}
