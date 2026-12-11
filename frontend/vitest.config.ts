// Unit tests run in plain Node, without the Cloudflare and React Router Vite plugins.
import { defineConfig } from "vitest/config";

export default defineConfig({
  resolve: { tsconfigPaths: true },
  test: { include: ["app/**/*.test.ts"] },
});
