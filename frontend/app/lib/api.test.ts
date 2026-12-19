import { afterEach, describe, expect, it, vi } from "vitest";
import { adminCall, apiGet, apiPost, photoUrl } from "./api";

const req = new Request("https://pages.example/admin/places?p=2");

function answer(status: number, body?: unknown) {
  vi.stubGlobal("fetch", vi.fn(async () => new Response(body === undefined ? null : JSON.stringify(body), { status })));
}
const thrown = async (p: Promise<unknown>) => p.then(() => null, (e) => e);

afterEach(() => vi.unstubAllGlobals());

describe("photoUrl", () => {
  it("adds the build-time API address (empty in tests) to an upload path", () => {
    expect(photoUrl("/uploads/a.jpg")).toBe("/uploads/a.jpg"); // API_BASE is read at build time: empty here
  });
  it("leaves full addresses and empty values alone", () => {
    expect(photoUrl("https://x.example/a.jpg")).toBe("https://x.example/a.jpg");
    expect(photoUrl("blob:abc")).toBe("blob:abc");
    expect(photoUrl(null)).toBe("");
    expect(photoUrl(undefined)).toBe("");
  });
});

describe("apiGet", () => {
  it("returns the JSON and sends cookies along", async () => {
    answer(200, { a: 1 });
    expect(await apiGet(req, "/api/v1/x")).toEqual({ a: 1 });
    const init = (fetch as unknown as ReturnType<typeof vi.fn>).mock.calls[0][1] as RequestInit;
    expect(init.credentials).toBe("include");
  });
  it.each([404, 403, 429])("turns %i into an error response for the page", async (status) => {
    answer(status);
    const e = await thrown(apiGet(req, "/api/v1/x"));
    expect(e.init?.status ?? e.status).toBe(status);
  });
  it("throws a plain error for a server failure or an unreachable API", async () => {
    answer(500);
    expect(await thrown(apiGet(req, "/api/v1/x"))).toBeInstanceOf(Error);
    vi.stubGlobal("fetch", vi.fn(async () => { throw new TypeError("blocked"); }));
    expect(await thrown(apiGet(req, "/api/v1/x"))).toBeInstanceOf(Error);
  });
});

describe("apiPost", () => {
  it("hands a 400 back to the form instead of throwing", async () => {
    answer(400, { error: "no" });
    expect(await apiPost(req, "/api/v1/x", { a: 1 })).toEqual({ status: 400, data: { error: "no" } });
  });
  it("accepts an empty 204", async () => {
    answer(204);
    expect(await apiPost(req, "/api/v1/x")).toEqual({ status: 204, data: null });
  });
  it("sends a FormData as multipart (no JSON content type)", async () => {
    answer(204);
    await apiPost(req, "/api/v1/x", new FormData());
    const init = (fetch as unknown as ReturnType<typeof vi.fn>).mock.calls[0][1] as RequestInit;
    expect((init.headers as Headers).has("Content-Type")).toBe(false);
  });
});

describe("adminCall", () => {
  it("sends a visitor who is not signed in to the login page and remembers the page they wanted", async () => {
    answer(401);
    const e = await thrown(adminCall(req, "GET", "/api/v1/admin/places"));
    expect(e).toBeInstanceOf(Response);
    expect(e.status).toBe(302);
    expect(e.headers.get("Location")).toBe("/admin/login?returnUrl=%2Fadmin%2Fplaces%3Fp%3D2");
  });
  it("lets the login pages see the 401", async () => {
    answer(401, { status: "error" });
    expect((await adminCall(req, "POST", "/api/v1/admin/login", {}, { allowAnonymous: true })).status).toBe(401);
  });
  it("404 is the 404 page unless allowed", async () => {
    answer(404);
    expect((await thrown(adminCall(req, "GET", "/api/v1/admin/x"))).init.status).toBe(404);
    expect((await adminCall(req, "GET", "/api/v1/admin/x", undefined, { allowMissing: true })).status).toBe(404);
  });
});
