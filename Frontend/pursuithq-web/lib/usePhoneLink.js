"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { homework as homeworkApi } from "@/lib/api";

const STORAGE_KEY = "pursuithq_phone_link";

const POLL_MS = 2_000;
/** After this long without a photo, ask less often. */
const QUIET_AFTER_MS = 10 * 60_000;
const QUIET_POLL_MS = 5_000;

/** The connection outlives a refresh, or a look at another page, in this tab. */
function remember(id) {
  try {
    if (id) sessionStorage.setItem(STORAGE_KEY, id);
    else sessionStorage.removeItem(STORAGE_KEY);
  } catch {
    // Storage is blocked: the student scans again after a refresh.
  }
}

function restore() {
  try {
    const id = typeof window === "undefined" ? null : sessionStorage.getItem(STORAGE_KEY);
    return id ? { id, connected: true } : null;
  } catch {
    return null;
  }
}

/**
 * A phone that sends homework photos to this page. Each one goes to `onPhoto`.
 *
 * The code sits after the # in the address, which browsers never send to a
 * server, so it does not end up in anybody's logs.
 */
export function usePhoneLink(onPhoto) {
  // { id, url, connected }. Connected once the first photo has arrived.
  const [link, setLink] = useState(restore);
  const [expired, setExpired] = useState(false);
  const [error, setError] = useState("");
  const id = link?.id;

  // The latest callback, so that a re-render does not restart the waiting.
  const deliver = useRef(onPhoto);
  useEffect(() => {
    deliver.current = onPhoto;
  });

  const connect = useCallback(async () => {
    setLink(null);
    setExpired(false);
    setError("");
    remember(null);

    try {
      const created = await homeworkApi.phoneLink();
      setLink({ id: created.id, url: `${window.location.origin}/phone#${created.code}`, connected: false });
    } catch (err) {
      setError(err.message);
    }
  }, []);

  const disconnect = useCallback(async () => {
    try {
      await homeworkApi.disconnectPhone();
      setLink(null);
      remember(null);
    } catch (err) {
      setError(err.message);
    }
  }, []);

  useEffect(() => {
    if (!id) return;

    let live = true;
    let timer;
    let lastPhoto = Date.now();

    async function check() {
      try {
        // A hidden tab leaves the photo waiting until somebody is looking.
        const photo = document.visibilityState === "visible" ? await homeworkApi.takePhonePhoto(id) : null;

        // Even if this page has just been left: the server has let go of it.
        if (photo) {
          lastPhoto = Date.now();
          deliver.current(photo);
          if (live) {
            remember(id);
            setLink((current) => (current?.id === id ? { ...current, connected: true } : current));
          }
        }
      } catch (err) {
        if (!live) return;
        if (err.status === 410) {
          remember(null);
          setLink(null);
          setExpired(true);
          return;
        }
        // One dropped request on bad wifi is not worth stopping for.
      }

      if (live) timer = setTimeout(check, Date.now() - lastPhoto > QUIET_AFTER_MS ? QUIET_POLL_MS : POLL_MS);
    }

    check();

    return () => {
      live = false;
      clearTimeout(timer);
    };
  }, [id]);

  return { url: link?.url, connected: Boolean(link?.connected), started: Boolean(link), expired, error, connect, disconnect };
}
