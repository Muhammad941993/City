// Short names for the API's shapes. They come from app/lib/api-schema.d.ts, which is generated from the
// API's OpenAPI document: run `npm run api:types` (with the .NET app running) after changing the API.
import type { components } from "./api-schema";

type S = components["schemas"];

export type SiteInfo = S["SiteInfo"];
export type HomePage = S["HomePage"];
export type CategoryItem = S["CategoryItem"];
export type PlaceCard = S["PlaceCard"];
export type PropertyCard = S["PropertyCard"];
export type CategoryPageResult = S["CategoryPageResult"];
export type PlaceDetail = S["PlaceDetail"];
export type SearchPageResult = S["SearchPageResult"];
export type PropertyDetail = S["PropertyDetail"];
export type AreaItem = S["AreaItem"];
