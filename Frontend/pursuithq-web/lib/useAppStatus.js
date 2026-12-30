// ---------------------------------------------------------------------------
// What is switched on right now: whether Student Pro can be bought, and
// whether AI is paused. Both are settings on the server (docs/Pausing.md), so
// turning them back on needs no change here.
//
// One request, shared by every component. Until it answers, or if it fails,
// Student Pro reads "coming soon": the safe thing to say about a price.
// ---------------------------------------------------------------------------

import { useSyncExternalStore } from "react";
import { appStatus } from "@/lib/api";

const UNKNOWN = { ready: false, billingOpen: false, aiPaused: false };

let snapshot = UNKNOWN;
let started = false;
const listeners = new Set();

function subscribe(listener) {
  listeners.add(listener);

  if (!started) {
    started = true;
    appStatus
      .get()
      .then((s) => {
        snapshot = { ready: true, billingOpen: s.billingEnabled, aiPaused: s.aiPaused };
        listeners.forEach((tell) => tell());
      })
      .catch(() => {
        // Asked again by the next component that needs it.
        started = false;
      });
  }

  return () => listeners.delete(listener);
}

/** @returns {{ ready: boolean, billingOpen: boolean, aiPaused: boolean }} */
export function useAppStatus() {
  return useSyncExternalStore(subscribe, () => snapshot, () => UNKNOWN);
}
