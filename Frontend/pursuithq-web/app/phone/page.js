'use client';

// ---------------------------------------------------------------------------
// What a phone opens after scanning the QR code on Homework help.
//
// Sends photos to the computer that showed the code, which is after the # in
// the address. A phone that is not signed in goes to /login first and comes
// back here with the same code (lib/returnTo.js).
// ---------------------------------------------------------------------------

import { useEffect, useRef, useState } from "react";
import Link from "next/link";
import { homework as homeworkApi } from "@/lib/api";
import { preparePhoto } from "@/lib/photo";
import FileButton from "@/components/FileButton";
import { useAuth } from "@/components/AuthProvider";

/** How often to ask whether the computer has disconnected this phone. */
const CHECK_MS = 3_000;

/**
 * The computer collects one photo at a time, every couple of seconds. A second
 * one sent too soon gets a 409, so wait a moment and send it again.
 */
async function deliver(code, photo) {
  for (let tries = 1; ; tries++) {
    try {
      return await homeworkApi.sendPhonePhoto(code, photo);
    } catch (err) {
      if (err.status !== 409 || tries === 4) throw err;
      await new Promise((resolve) => setTimeout(resolve, 2_500));
    }
  }
}

export default function PhonePage() {
  const { user, loading } = useAuth();
  // ready | sending | sent | disconnected | expired. "sent" can send the next
  // one. "expired" is a code that never worked here.
  const [state, setState] = useState("ready");
  const [error, setError] = useState("");
  // Whether this code has worked, which says how to explain it stopping.
  const worked = useRef(false);

  const signedIn = !loading && Boolean(user);
  const over = state === "disconnected" || state === "expired";
  // A photo on its way finds out for itself.
  const watching = signedIn && !over && state !== "sending";

  useEffect(() => {
    if (!watching) return;

    let live = true;
    let timer;

    async function check() {
      clearTimeout(timer);
      const code = window.location.hash.slice(1);

      if (code && document.visibilityState === "visible") {
        try {
          await homeworkApi.checkPhone(code);
          worked.current = true;
        } catch (err) {
          if (!live) return;
          if (err.status === 410) {
            setError("");
            setState(worked.current ? "disconnected" : "expired");
            return;
          }
          // One dropped request on bad wifi is not a disconnection.
        }
      }

      if (live) {
        clearTimeout(timer);
        timer = setTimeout(check, CHECK_MS);
      }
    }

    check();
    // Straight away when the phone is unlocked, or back from the camera.
    document.addEventListener("visibilitychange", check);

    return () => {
      live = false;
      clearTimeout(timer);
      document.removeEventListener("visibilitychange", check);
    };
  }, [watching]);

  // A new code scanned into this same tab only changes the part after the #,
  // which does not reload the page.
  useEffect(() => {
    function restart() {
      worked.current = false;
      setError("");
      setState("ready");
    }

    window.addEventListener("hashchange", restart);
    return () => window.removeEventListener("hashchange", restart);
  }, []);

  async function send(file) {
    const code = window.location.hash.slice(1);
    if (!code) {
      setState("expired");
      return;
    }

    setState("sending");
    setError("");

    try {
      await deliver(code, await preparePhoto(file));
      worked.current = true;
      setState("sent");
    } catch (err) {
      if (err.status === 410) {
        setState(worked.current ? "disconnected" : "expired");
        return;
      }
      setError(err.message);
      setState("ready");
    }
  }

  const sending = state === "sending";

  // No camera button until the sign-in check is over: being sent to /login
  // halfway through a photo would lose it.
  if (!signedIn) {
    return <p role="status" className="px-6 py-24 text-center text-slate-600">Getting ready...</p>;
  }

  return (
    <div className="mx-auto flex min-h-[80vh] max-w-sm flex-col justify-center px-6 py-10 text-center">
      <p className="text-sm font-medium text-indigo-700">PursuitHQ homework help</p>

      <div aria-live="polite">
        {state === "sent" ? (
          <>
            <h1 className="mt-2 font-serif text-3xl font-medium tracking-tight">Photo sent</h1>
            <p className="mt-2 text-slate-600">It&apos;s on its way to your computer. Keep this page open for the next problem.</p>
          </>
        ) : state === "disconnected" ? (
          <>
            <h1 className="mt-2 font-serif text-3xl font-medium tracking-tight">Phone disconnected</h1>
            <p className="mt-2 text-slate-600">
              Photos no longer go to your computer. To connect again, scan a new code from it.
            </p>
          </>
        ) : state === "expired" ? (
          <>
            <h1 className="mt-2 font-serif text-3xl font-medium tracking-tight">This code no longer works</h1>
            <p className="mt-2 text-slate-600">
              Get a new code on your computer and scan it.
            </p>
          </>
        ) : (
          <>
            <h1 className="mt-2 font-serif text-3xl font-medium tracking-tight">
              {sending ? "Sending..." : "Photograph your problem"}
            </h1>
            <p className="mt-2 text-slate-600">
              {sending ? "Keep this page open." : "Get the whole problem in the picture, in good light."}
            </p>
          </>
        )}
      </div>

      {over && (
        <Link
          href="/study/homework"
          className="mt-8 rounded-md bg-indigo-600 px-4 py-3 font-medium text-white transition hover:bg-indigo-700"
        >
          Use homework help on this phone
        </Link>
      )}

      {!over && (
        <div className="mt-8 flex flex-col gap-3">
          <FileButton
            accept="image/*"
            capture
            onFile={send}
            disabled={sending}
            className="rounded-md bg-indigo-600 px-4 py-3 font-medium text-white transition hover:bg-indigo-700 disabled:opacity-50"
          >
            {state === "sent" ? "Photograph the next problem" : "Take a photo"}
          </FileButton>
          <FileButton
            accept="image/*"
            onFile={send}
            disabled={sending}
            className="rounded-md border border-slate-300 px-4 py-3 font-medium text-slate-700 transition hover:bg-slate-50 disabled:opacity-50"
          >
            Choose a photo
          </FileButton>
        </div>
      )}

      {error && (
        <p role="alert" className="mt-4 rounded-md border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700">
          {error}
        </p>
      )}

      {state === "ready" && (
        <p className="mt-6 text-xs text-slate-500">
          The photo goes to the computer showing the code. Only continue if you opened that code yourself.
        </p>
      )}
    </div>
  );
}
