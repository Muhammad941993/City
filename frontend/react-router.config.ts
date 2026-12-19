import type { Config } from "@react-router/dev/config";

export default {
  // Browser-only site (SPA mode): `npm run build` writes plain files to build/client for Cloudflare Pages,
  // and every page loads its data from the browser (clientLoader / clientAction).
  ssr: false,
} satisfies Config;
