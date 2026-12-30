'use client';

// ---------------------------------------------------------------------------
// Shown once, app-wide, whenever the API refuses an AI credit.
//
// lib/api.js announces every refusal ("pursuithq:ai-limit"), so no page with
// an AI button needs its own copy of this. Dismissible, and it never blocks
// anything else: the rest of PursuitHQ keeps working without credits.
//
// Points to the pricing page, which says "coming soon" itself while billing
// is switched off on the server.
// ---------------------------------------------------------------------------

import { useEffect, useState } from "react";
import Link from "next/link";
import { auth } from "@/lib/api";

export default function UpgradeModal() {
  const [limit, setLimit] = useState(null);
  const [resend, setResend] = useState({ busy: false, message: "" });

  useEffect(() => {
    function onLimit(e) {
      setResend({ busy: false, message: "" });
      setLimit(e.detail ?? null);
    }

    window.addEventListener("pursuithq:ai-limit", onLimit);
    return () => window.removeEventListener("pursuithq:ai-limit", onLimit);
  }, []);

  useEffect(() => {
    if (!limit) return;

    function onKey(e) {
      if (e.key === "Escape") setLimit(null);
    }

    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  }, [limit]);

  if (!limit) return null;

  const close = () => setLimit(null);
  const needsVerify = limit.error === "EmailNotVerified";
  const paused = limit.error === "FreeTierPaused";
  const allPaused = limit.error === "AiPaused";

  async function sendVerification() {
    setResend({ busy: true, message: "" });

    try {
      await auth.resendVerification();
      setResend({ busy: false, message: "Sent. Check your inbox for the link." });
    } catch (err) {
      setResend({ busy: false, message: err.message });
    }
  }

  const title = allPaused
    ? "AI is paused for now"
    : needsVerify
    ? "Verify your email first"
    : paused
      ? "Free AI is paused for now"
      : "You're out of credits for this";

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center px-6 py-6">
      <button
        aria-label="Close"
        onClick={close}
        className="absolute inset-0 h-full w-full bg-slate-900/25"
      />

      <div
        role="dialog"
        aria-modal="true"
        aria-labelledby="upgrade-title"
        className="relative w-full max-w-md rounded-xl border border-slate-200 bg-white shadow-xl"
      >
        <div className="flex items-center justify-between border-b border-slate-200 px-5 py-4">
          <h2 id="upgrade-title" className="font-medium text-slate-900">
            {title}
          </h2>
          <button
            onClick={close}
            className="rounded-md px-2 py-1 text-sm text-slate-500 hover:bg-slate-100"
          >
            Close
          </button>
        </div>

        <div className="space-y-4 px-5 py-5">
          <p className="text-sm text-slate-700">{limit.message}</p>

          {allPaused ? null : needsVerify ? (
            <div className="space-y-2">
              <button
                onClick={sendVerification}
                disabled={resend.busy}
                className="rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white transition hover:bg-indigo-700 disabled:opacity-60"
              >
                {resend.busy ? "Sending..." : "Send me a new link"}
              </button>
              {resend.message && <p className="text-sm text-slate-600">{resend.message}</p>}
            </div>
          ) : (
            <div className="rounded-md border border-indigo-200 bg-indigo-50 px-4 py-3">
              <p className="text-sm font-medium text-indigo-900">Get more with Student Pro</p>
              <p className="mt-1 text-sm text-indigo-800">
                Hundreds of AI study messages and dozens of study tools every month, from $9 a
                month or $29 for a semester. Your courses, calendar, assignments and group chats
                stay free either way.
              </p>
              <Link
                href="/pricing"
                onClick={close}
                className="mt-3 inline-block rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white transition-colors hover:bg-indigo-700"
              >
                See Student Pro
              </Link>
            </div>
          )}

          <div className="flex items-center justify-between">
            {!allPaused && <Link
              href="/settings#plan"
              onClick={close}
              className="text-sm font-medium text-indigo-600 hover:underline"
            >
              See your credits
            </Link>}
            <button
              onClick={close}
              className="rounded-md border border-slate-200 px-4 py-2 text-sm font-medium text-slate-700 hover:bg-slate-50"
            >
              {allPaused ? "OK" : "Not now"}
            </button>
          </div>
        </div>
      </div>
    </div>
  );
}
