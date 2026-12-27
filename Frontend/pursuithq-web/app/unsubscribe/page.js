'use client';

// ---------------------------------------------------------------------------
// Where the visible "unsubscribe" link in an email footer lands.
//
// The API's GET handler redirects here with the token rather than acting on
// it, and nothing is switched off until the button below is pressed. That
// deliberate extra click is not friction for its own sake: link prefetchers,
// spam filters and corporate mail scanners all follow links in email without
// anyone having clicked them, and a GET that unsubscribed on sight would turn
// people's reminders off before they ever opened the message.
//
// Mail clients that support one-click unsubscribe never reach this page. They
// POST straight to the API, which is the whole point of the
// List-Unsubscribe-Post header.
// ---------------------------------------------------------------------------

import { Suspense, useState } from "react";
import Link from "next/link";
import { useSearchParams } from "next/navigation";
import AuthShell from "@/components/AuthShell";

const API_URL = process.env.NEXT_PUBLIC_API_URL || "http://localhost:5051";

// useSearchParams needs a Suspense boundary, or the production build fails
// to prerender this page. Same pattern as verify-email.
export default function UnsubscribePage() {
  return (
    <Suspense
      fallback={<div role="status" className="px-6 py-10 text-center text-slate-500">Loading…</div>}
    >
      <Unsubscribe />
    </Suspense>
  );
}

function Unsubscribe() {
  const token = useSearchParams().get("token") || "";

  const [state, setState] = useState("ready");
  const [error, setError] = useState("");

  async function unsubscribe() {
    setError("");
    setState("working");

    try {
      // No auth header, by design. This has to work for somebody who is not
      // signed in - the signature in the token is what authorises it.
      const res = await fetch(
        `${API_URL}/api/email/unsubscribe?token=${encodeURIComponent(token)}`,
        { method: "POST" }
      );

      if (!res.ok) {
        const body = await res.json().catch(() => null);
        throw new Error(body?.message || "That link is not valid.");
      }

      setState("done");
    } catch (err) {
      setError(err.message);
      setState("ready");
    }
  }

  if (!token) {
    return (
      <AuthShell title="Unsubscribe">
        <div className="space-y-4">
          <p className="text-sm text-slate-700">
            This link is missing its unsubscribe code, so there is nothing to act
            on. Open the link from the bottom of the email again, or turn email
            off in your settings.
          </p>
          <Link
            href="/settings"
            className="block text-center text-sm font-medium text-indigo-600 hover:underline"
          >
            Go to settings
          </Link>
        </div>
      </AuthShell>
    );
  }

  if (state === "done") {
    return (
      <AuthShell title="Unsubscribed">
        <div className="space-y-4">
          <p className="text-sm font-medium text-slate-900">
            That is switched off.
          </p>
          <p className="text-sm text-slate-700">
            PursuitHQ will not email you again. Your account and everything in it
            is untouched - reminders, deadlines and messages still appear when
            you open the app, you just will not be emailed about them.
          </p>
          <p className="text-sm text-slate-600">
            Changed your mind? Email can be turned back on in your settings at
            any time.
          </p>
          <Link
            href="/settings"
            className="block text-center text-sm font-medium text-indigo-600 hover:underline"
          >
            Go to settings
          </Link>
        </div>
      </AuthShell>
    );
  }

  return (
    <AuthShell title="Unsubscribe">
      <div className="space-y-4">
        <p className="text-sm text-slate-700">
          This stops <strong>all</strong> email from PursuitHQ: assignment
          reminders, event reminders, digests, and notifications about messages
          and connection requests.
        </p>

        <p className="text-sm text-slate-600">
          Password resets and account confirmations are not affected - those are
          only ever sent because you asked for them.
        </p>

        {error && (
          <div role="alert" className="rounded-md border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700">
            {error}
          </div>
        )}

        <button
          type="button"
          onClick={unsubscribe}
          disabled={state === "working"}
          className="w-full rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white transition hover:bg-indigo-700 disabled:opacity-50"
        >
          {state === "working" ? "Unsubscribing..." : "Unsubscribe me"}
        </button>

        <p className="text-center text-sm text-slate-600">
          Want fewer emails rather than none?{" "}
          <Link href="/settings" className="font-medium text-indigo-600 hover:underline">
            Choose in settings
          </Link>
        </p>
      </div>
    </AuthShell>
  );
}
