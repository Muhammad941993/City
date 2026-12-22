// The install button (menu item + home page card) and its help window (decision 057).
import { useEffect, useRef, useState, useSyncExternalStore } from "react";
import { cardIsDue, helpFor, type InstallHelp } from "~/lib/install";
import { Icon } from "./Icon";

/** Chrome, Edge and Samsung Internet hand us this event; TypeScript has no type for it. */
type InstallPromptEvent = Event & { prompt(): Promise<unknown> };

type State = { prompt: InstallPromptEvent | null; help: InstallHelp | null; standalone: boolean };

const SERVER_STATE: State = { prompt: null, help: null, standalone: false };
const LAST_SEEN = "cg.install.seen";
const THIS_VISIT = "cg.install.visit";
const INSTALLED = "cg.install.done";

let state = SERVER_STATE;
const listeners = new Set<() => void>();
const set = (change: Partial<State>) => {
  state = { ...state, ...change };
  listeners.forEach((l) => l());
};

// Listen as soon as this file loads: the browser fires the event once, often before any page is on screen.
if (typeof window !== "undefined") {
  const appWindow = matchMedia("(display-mode: standalone)");
  const isStandalone = () => appWindow.matches || (navigator as { standalone?: boolean }).standalone === true;
  state = { ...state, standalone: isStandalone() };
  appWindow.addEventListener("change", () => set({ standalone: isStandalone() }));
  window.addEventListener("beforeinstallprompt", (e) => {
    e.preventDefault(); // our button opens the window instead of the browser's one-time message
    store(() => localStorage.removeItem(INSTALLED)); // offered again = not installed (any more)
    set({ prompt: e as InstallPromptEvent });
  });
  window.addEventListener("appinstalled", () => {
    store(() => localStorage.setItem(INSTALLED, "1"));
    set({ prompt: null });
  });
}

/** Browser storage can be switched off and then throws; the install card is not worth a broken page. */
function store<T>(use: () => T): T | undefined {
  try {
    return use();
  } catch {
    return undefined;
  }
}

function useInstall(): State {
  return useSyncExternalStore(
    (l) => {
      listeners.add(l);
      return () => listeners.delete(l);
    },
    () => state,
    () => SERVER_STATE,
  );
}

/** False inside the installed app, where offering to install makes no sense. */
export function useCanInstall(): boolean {
  return !useInstall().standalone;
}

/** Opens the browser's install window, or the manual steps where there is none (iPhone) or it was already used. */
async function install() {
  const help = helpFor(navigator.userAgent, navigator.maxTouchPoints);
  const { prompt } = state;
  if (!prompt) return set({ help });
  set({ prompt: null }); // an event opens the window only once
  try {
    await prompt.prompt();
  } catch {
    set({ help });
  }
}

export function InstallMenuItem() {
  return (
    <button type="button" onClick={install}>
      <Icon name="download" size={22} />
      نزّل التطبيق
    </button>
  );
}

/** Home page card (phones only, by CSS): one visit, then away for 30 days. */
export function InstallCard() {
  const canInstall = useCanInstall();
  const [due, setDue] = useState(false);
  const card = useRef<HTMLElement>(null);
  const visible = canInstall && due;

  useEffect(() => {
    // No storage = no way to remember it was shown, so do not nag on every page view.
    setDue(
      store(() => {
        if (localStorage.getItem(INSTALLED)) return false;
        const seen = localStorage.getItem(LAST_SEEN);
        return cardIsDue(seen === null ? null : Number(seen), sessionStorage.getItem(THIS_VISIT) === "1", Date.now());
      }) ?? false,
    );
    const onInstalled = () => setDue(false);
    window.addEventListener("appinstalled", onInstalled);
    return () => window.removeEventListener("appinstalled", onInstalled);
  }, []);

  // The 30 days start when the card is really on screen: it sits low on the page and is hidden on wide screens.
  useEffect(() => {
    if (!visible || !card.current) return;
    const observer = new IntersectionObserver(
      (entries) => {
        if (!entries.some((e) => e.isIntersecting)) return;
        observer.disconnect();
        store(() => {
          localStorage.setItem(LAST_SEEN, String(Date.now()));
          sessionStorage.setItem(THIS_VISIT, "1");
        });
      },
      { threshold: 0.5 },
    );
    observer.observe(card.current);
    return () => observer.disconnect();
  }, [visible]);

  if (!visible) return null;

  function close() {
    store(() => {
      localStorage.setItem(LAST_SEEN, String(Date.now()));
      sessionStorage.removeItem(THIS_VISIT);
    });
    setDue(false);
  }

  return (
    <section ref={card} className="card pad install-card" aria-labelledby="install-title">
      <div className="install-text">
        <h2 id="install-title">خلّي الدليل على موبايلك</h2>
        <p className="muted">افتحه بضغطة واحدة زي أي تطبيق</p>
      </div>
      <button className="icon-btn" type="button" onClick={close} aria-label="إخفاء">
        <Icon name="close" size={20} />
      </button>
      <button className="btn btn-primary" type="button" onClick={install}>
        <Icon name="download" size={20} /> نزّل التطبيق
      </button>
    </section>
  );
}

const STEPS: Record<InstallHelp, string[]> = {
  ios: ["دوس على زرار المشاركة في المتصفح (مربع وفيه سهم لفوق).", "انزل واختار «إضافة إلى الشاشة الرئيسية» (Add to Home Screen).", "دوس «إضافة» (Add)."],
  android: ["افتح قايمة المتصفح (⋮).", "اختار «تثبيت التطبيق» أو «إضافة إلى الشاشة الرئيسية».", "وافق على التثبيت."],
  desktop: ["افتح الموقع من Chrome أو Edge.", "دوس على علامة التثبيت في آخر شريط العنوان، أو افتح قايمة المتصفح.", "اختار «تثبيت» (Install)."],
  inapp: ["المتصفح اللي جوه فيسبوك وإنستجرام مش بيقدر ينزّل التطبيق.", "افتح القايمة (⋯) واختار الفتح في المتصفح: Chrome أو Safari.", "دوس «نزّل التطبيق» من هناك."],
};

/** The manual steps, in a window. Rendered once in the layout, so it works from the menu and the card. */
export function InstallHelpDialog() {
  const { help } = useInstall();
  const dialog = useRef<HTMLDialogElement>(null);

  useEffect(() => {
    if (help) dialog.current?.showModal();
  }, [help]);

  if (!help) return null;
  return (
    <dialog
      ref={dialog}
      className="install-help"
      aria-labelledby="install-help-title"
      onClose={() => set({ help: null })}
      onClick={(e) => e.target === e.currentTarget && e.currentTarget.close()}
    >
      <div className="stack pad">
        <h2 id="install-help-title">إزاي تنزّل التطبيق</h2>
        <ol>
          {STEPS[help].map((s) => (
            <li key={s}>{s}</li>
          ))}
        </ol>
        <button className="btn btn-primary btn-block" type="button" onClick={() => dialog.current?.close()}>
          تمام
        </button>
      </div>
    </dialog>
  );
}
