"use client";

import { useEffect } from "react";

/** With no touch, key or news for this long, polling slows down. */
const IDLE_AFTER_MS = 60_000;
const IDLE_POLL_MS = 30_000;

const ACTIVITY = ["pointermove", "pointerdown", "keydown", "scroll", "touchstart"];

/**
 * Calls `task` now and then every `fastMs`, for as long as somebody is there.
 *
 * A conversation left open on a screen nobody is using otherwise asks the
 * server the same questions all day, and those tabs are most of the load as
 * the number of students grows. So: nothing while the tab is hidden, every 30
 * seconds once it has been left alone for a minute, and straight back to full
 * speed on the first movement.
 *
 * `task` gets a function that says whether it is still wanted, for answers that
 * arrive late, and may return true for "there was something new", which counts
 * as activity. Wrap it in useCallback: a new function restarts the polling.
 */
export function usePolling(task, fastMs) {
  useEffect(() => {
    let live = true;
    let timer;
    let lastActive = Date.now();
    let slow = false;

    async function run() {
      clearTimeout(timer);

      if (document.visibilityState === "visible") {
        const news = await task(() => live);
        if (news === true) lastActive = Date.now();
        if (!live) return;
      }

      slow = Date.now() - lastActive > IDLE_AFTER_MS;
      clearTimeout(timer);
      timer = setTimeout(run, slow ? IDLE_POLL_MS : fastMs);
    }

    function wake() {
      lastActive = Date.now();
      if (!slow) return;

      slow = false;
      run();
    }

    function onVisible() {
      if (document.visibilityState !== "visible") return;
      slow = true;
      wake();
    }

    run();

    for (const name of ACTIVITY) {
      window.addEventListener(name, wake, { passive: true, capture: true });
    }
    document.addEventListener("visibilitychange", onVisible);

    return () => {
      live = false;
      clearTimeout(timer);
      for (const name of ACTIVITY) window.removeEventListener(name, wake, { capture: true });
      document.removeEventListener("visibilitychange", onVisible);
    };
  }, [task, fastMs]);
}
