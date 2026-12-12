import { type RouteConfig, index, route } from "@react-router/dev/routes";

// Pages are added here group by group in Phase 3 (docs/frontend-plan.md).
export default [
  index("routes/home.tsx"),
  route("directory", "routes/directory.tsx"),
  route("directory/:slug", "routes/category.tsx"),
  route("places/:id", "routes/place.tsx"),
] satisfies RouteConfig;
