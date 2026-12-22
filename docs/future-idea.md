# Future ideas

Good ideas we decided not to build yet. Each one says what problem it solves, how it would work, and when it is worth doing.
When an idea is built, log the decision in `docs/decisions.md` and remove it from here.

---

## WhatsApp and Facebook previews with ISR

- **Problem:** Every place or property link shared on WhatsApp or Facebook shows the same general site title and picture.
  Those apps read the page without running its code, and our static page is empty until the code runs (decision 047).
- **Idea:** Prepare only the place and property pages with their real title, price and photo (ISR: a ready copy that
  refreshes itself). Every other page stays a static file, as today.
- **How it works:** A small Cloudflare Pages Function answers `/places/:id` and `/properties/:id`.
  1. No copy yet: ask the API, put the real title, description and photo in the page, keep it, send it.
  2. A copy less than 10 minutes old: send it.
  3. An older copy: send it at once, and make a new one in the background.
  4. API down or listing gone: send the old copy, or today's normal page. The page must never break because of this.
- **Example:** 50 different places shared by 50 people is about 50 page builds. If 5,000 people then open the links, they get
  the ready copies. The open page still loads the latest details from the API, so only the preview can be a little old.
- **Cost:** Free up to 100,000 requests a day (Cloudflare's free plan; check the current number before building).
- **Limits:** The preview can be about 10 minutes old, longer on a page nobody opens. Each Cloudflare location keeps its
  own copy, and WhatsApp keeps its own copy of links that were already shared.
- **Watch out for:**
  - The API allows 100 requests a minute from one address, and Cloudflare's page builds may share a few addresses. Keep each
    build to as few API calls as possible, and send a User-Agent (the API refuses calls without one).
  - The security headers in `_headers` may not be added to a Function's answer; copy them if needed.
  - React must start cleanly on the changed page. If not, give the prepared page only to link-preview and search bots.
  - The title rules live in `frontend/app/lib/meta.ts`, `routes/place.tsx` and `routes/property.tsx`. Share them between the
    browser and the Function, so they never disagree.
- **Do it when:** The directory has real places and people start sharing links often. Best after the move to an own domain,
  so shared links do not change their address.
