'use client';

// ---------------------------------------------------------------------------
// The signed-in student's plan and AI credits, shared by every component that
// shows them.
//
// One small store rather than a fetch per component: the credit counts appear
// beside several buttons on one page, and each fetching /api/usage on its own
// would be several identical requests to show one number. It refreshes itself
// when lib/api.js announces that an AI request succeeded or was refused.
//
// useSyncExternalStore rather than useEffect + useState: the subscription is
// the thing that starts the first load, so nothing sets state inside an
// effect body.
// ---------------------------------------------------------------------------

import { useSyncExternalStore } from "react";
import { usage as usageApi, getToken } from "@/lib/api";

let snapshot = { usage: null, loading: false, error: null };
const listeners = new Set();
let inFlight = null;

function emit(next) {
  snapshot = next;
  listeners.forEach((listener) => listener());
}

/** Fetches the latest counts. Safe to call often: overlapping calls share one request. */
export function refreshUsage() {
  if (typeof window === "undefined" || !getToken()) return Promise.resolve(null);
  if (inFlight) return inFlight;

  emit({ ...snapshot, loading: true });

  inFlight = usageApi
    .get()
    .then((data) => {
      emit({ usage: data, loading: false, error: null });
      return data;
    })
    .catch((err) => {
      emit({ ...snapshot, loading: false, error: err.message });
      return null;
    })
    .finally(() => {
      inFlight = null;
    });

  return inFlight;
}

function onChange() {
  refreshUsage();
}

function subscribe(listener) {
  listeners.add(listener);

  if (listeners.size === 1 && typeof window !== "undefined") {
    window.addEventListener("pursuithq:usage-changed", onChange);
    window.addEventListener("pursuithq:ai-limit", onChange);
  }

  if (!snapshot.usage && !inFlight) refreshUsage();

  return () => {
    listeners.delete(listener);

    if (listeners.size === 0 && typeof window !== "undefined") {
      window.removeEventListener("pursuithq:usage-changed", onChange);
      window.removeEventListener("pursuithq:ai-limit", onChange);
    }
  };
}

const getSnapshot = () => snapshot;
const serverSnapshot = { usage: null, loading: false, error: null };
const getServerSnapshot = () => serverSnapshot;

/**
 * @returns {{ usage: object|null, loading: boolean, error: string|null }}
 *   `usage` is the /api/usage response: plan, isPro, emailVerified,
 *   freeTierPaused and a `features` list.
 */
export function useUsage() {
  return useSyncExternalStore(subscribe, getSnapshot, getServerSnapshot);
}

/** One feature's counts ("StudyChat", "StudyTools", ...), or null while loading. */
export function useFeatureUsage(feature) {
  const { usage } = useUsage();
  return usage?.features?.find((f) => f.feature === feature) ?? null;
}

/** Forget everything, e.g. on sign-out, so the next account starts clean. */
export function resetUsage() {
  emit({ usage: null, loading: false, error: null });
}

/** "7 of 10 free left", "290 left this month" - the short form shown beside a button. */
// Short names for the badges, which sit side by side and must each say what
// they count. [one, many].
const BADGE_NAMES = {
  StudyChat: ["AI message", "AI messages"],
  StudyTools: ["guide or test", "guides & tests"],
  ResumeAi: ["resume check", "resume checks"],
  JobMatch: ["job match", "job matches"],
  SyllabusImport: ["syllabus import", "syllabus imports"],
  HomeworkHelp: ["homework problem", "homework problems"],
};

/** "8 free AI messages left", "No free job matches left", "12 guides & tests left this month". */
export function describeRemaining(f) {
  if (!f) return "";

  const [one, many] = BADGE_NAMES[f.feature] ?? [f.label, f.label];
  const name = f.remaining === 1 ? one : many;
  const free = f.period === "Lifetime" ? "free " : "";
  const when = f.period === "Lifetime" ? "" : " this month";

  return f.remaining === 0
    ? `No ${free}${many} left${when}`
    : `${f.remaining} ${free}${name} left${when}`;
}

/** "January 1", for a reset date sent as UTC. */
export function formatResetDate(iso) {
  if (!iso) return "";
  return new Date(iso).toLocaleDateString(undefined, {
    month: "long",
    day: "numeric",
    timeZone: "UTC",
  });
}
