// /suggestions — "what should we build next": a public poll plus a form to add an idea (port of Suggestions/Index.cshtml).
// Votes and new ideas are sent to the API from the actions below; the vote cookie the API returns is set here.
import { Form, data, redirect, useNavigation, useSearchParams } from "react-router";
import type { Route } from "./+types/suggestions";
import type { RouteHandle } from "~/root";
import { Icon } from "~/components/Icon";
import { Turnstile } from "~/components/Turnstile";
import { apiGet, apiPost } from "~/lib/api.server";
import { voteSetCookie } from "~/lib/api-headers";
import { pageMeta } from "~/lib/meta";
import type { SuggestionsPage } from "~/lib/types";

export const handle: RouteHandle = { nav: "suggestions" };

const MAX_LENGTH = 300; // Suggestion.MaxLength; the API checks it for real, this only limits the box

export async function loader({ request }: Route.LoaderArgs) {
  return apiGet<SuggestionsPage>(request, "/api/v1/suggestions");
}

export async function action({ request }: Route.ActionArgs) {
  const form = await request.formData();
  const intent = form.get("intent");

  if (intent === "vote") {
    const id = String(form.get("id") ?? "");
    if (!/^\d{1,9}$/.test(id)) throw data("Not Found", { status: 404 });
    const res = await apiPost<{ voted: boolean; cookie: string }>(request, `/api/v1/suggestions/${id}/vote`);
    const headers = new Headers();
    if (res.data) headers.append("Set-Cookie", voteSetCookie(res.data.cookie, new URL(request.url).protocol === "https:"));
    return redirect(`/suggestions#opt-${id}`, { headers });
  }

  if (intent === "add") {
    const text = String(form.get("text") ?? "").slice(0, 1000);
    const res = await apiPost<{ error?: string }>(request, "/api/v1/suggestions", {
      text,
      turnstileToken: String(form.get("cf-turnstile-response") ?? ""),
    });
    if (res.status === 204) return redirect("/suggestions?sent=true");
    return data({ error: res.data?.error ?? "حصلت مشكلة، جرّب تاني.", text }, { status: 400 });
  }

  throw data("Bad Request", { status: 400 });
}

export function meta({ matches, location }: Route.MetaArgs) {
  const root = matches[0].loaderData;
  if (!root) return [];
  return pageMeta({
    ...root,
    location,
    title: "اقترح ميزة جديدة",
    description: `قولنا إيه الميزة اللي نضيفها في ${root.site.siteName}، وصوّت على اقتراحات الناس.`,
    canonicalPath: "/suggestions", // ?sent=true is the same page
  });
}

export default function Suggestions({ loaderData, actionData, matches }: Route.ComponentProps) {
  const { options, totalVotes } = loaderData;
  const site = matches[0].loaderData.site;
  const [params] = useSearchParams();
  const sent = params.get("sent") === "true" && !actionData?.error;
  const adding = useNavigation().formData?.get("intent") === "add";
  const max = options.reduce((m, o) => Math.max(m, o.votes), 0);

  return (
    <div className="page narrow" style={{ margin: "0 auto" }}>
      <section className="card pad stack">
        <h1>إيه الميزة اللي نضيفها بعد كده؟</h1>
        <p className="muted">
          اختار اللي نفسك فيه (ممكن أكتر من واحد)، أو اقترح فكرة جديدة. اضغط تاني على اختيارك لو عايز تلغيه.
        </p>

        {sent && (
          <div className="notice notice-ok" role="status">
            وصلنا اقتراحك وهيتراجع قبل ما يظهر للناس. شكرًا!
          </div>
        )}

        {options.length === 0 ? (
          <div className="empty">لسه مفيش اقتراحات منشورة. كن أول واحد يقترح!</div>
        ) : (
          <div className="poll" role="list">
            {options.map((o) => {
              const pct = totalVotes === 0 ? 0 : Math.round((o.votes * 100) / totalVotes);
              const bar = max === 0 ? 0 : Math.round((o.votes * 100) / max);
              return (
                <Form method="post" id={`opt-${o.id}`} key={o.id} role="listitem" preventScrollReset>
                  <input type="hidden" name="intent" value="vote" />
                  <input type="hidden" name="id" value={o.id} />
                  <button className="poll-opt" type="submit" aria-pressed={o.voted}>
                    <span className="poll-bar" style={{ width: `${bar}%` }} />
                    <span className="poll-check">{o.voted && <Icon name="check" size={18} stroke={3} />}</span>
                    <span className="poll-text">{o.text}</span>
                    <span className="poll-count">
                      {o.votes}
                      <small> · {pct}%</small>
                    </span>
                  </button>
                </Form>
              );
            })}
          </div>
        )}

        <details className="poll-add" open={actionData?.error ? true : undefined}>
          <summary>
            <Icon name="plus" size={20} stroke={2.4} /> أضف اقتراحك
          </summary>
          <Form method="post" className="stack" style={{ marginTop: 12 }}>
            <input type="hidden" name="intent" value="add" />
            <label className="field">
              اقتراحك <span className="hint">(لحد {MAX_LENGTH} حرف) — بيتراجع قبل ما يظهر للناس</span>
              <textarea className="input" name="text" rows={3} maxLength={MAX_LENGTH} required defaultValue={actionData?.text ?? ""} />
            </label>
            {actionData?.error && (
              <span className="error" role="alert">
                {actionData.error}
              </span>
            )}
            <Turnstile siteKey={site.turnstileSiteKey} resetOn={actionData} />
            <button className="btn btn-primary btn-block" type="submit" disabled={adding}>
              إرسال
            </button>
          </Form>
        </details>
      </section>
    </div>
  );
}
