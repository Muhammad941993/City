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
export type SuggestionsPage = S["SuggestionsPage"];
export type PlaceFormOptions = S["PlaceFormOptions"];
export type PropertyFormOptions = S["PropertyFormOptions"];
export type PlaceFormData = S["PlaceFormData"];
export type AdminQueue = S["AdminQueue"];
export type LoginResult = S["LoginResult"];
export type AdminPlaceRow = S["AdminPlaceRow"];
export type AdminPlaceDetail = S["AdminPlaceDetail"];
export type AdminPropertyRow = S["AdminPropertyRow"];
export type AdminPropertyDetail = S["AdminPropertyDetail"];
export type SavedId = S["SavedId"];
export type AdminSuggestionList = S["AdminSuggestionList"];
export type AdminLogPage = S["AdminLogPage"];
export type AdminSettings = S["AdminSettings"];
export type ActionMessage = S["ActionMessage"];
export type AdminTaxonomy = S["AdminTaxonomy"];
export type AdminSecurity = S["AdminSecurity"];
export type EnableTwoFactorResult = S["EnableTwoFactorResult"];
export type AdminCategoryRow = S["AdminCategoryRow"];
export type AdminImportInfo = S["AdminImportInfo"];
export type AdminImportPreview = S["AdminImportPreview"];
export type ImportTemplate = S["ImportTemplate"];
