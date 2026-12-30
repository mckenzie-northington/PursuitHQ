'use client';

// ---------------------------------------------------------------------------
// "Verify your email to use the AI features", on the pages that have them.
//
// Only there, and only until it is done. Everything else in PursuitHQ works
// without a verified address, so a banner on the calendar would be nagging
// about something that does not affect what the student is doing.
// ---------------------------------------------------------------------------

import { useState } from "react";
import { usePathname } from "next/navigation";
import { auth } from "@/lib/api";
import { useAuth } from "@/components/AuthProvider";
import { useUsage } from "@/lib/useUsage";
import { useAppStatus } from "@/lib/useAppStatus";

// Routes with an AI feature, plus settings, where the credits are listed.
export const AI_ROUTES = [/^\/study/, /^\/courses\/[^/]+\/(flashcards|tests|guides)/, /^\/resume/, /^\/settings/];

export default function VerifyEmailBanner() {
  const { user } = useAuth() ?? {};
  const pathname = usePathname();
  const { usage } = useUsage();
  const { aiPaused } = useAppStatus();
  const [state, setState] = useState({ busy: false, message: "", hidden: false });

  if (!user || !usage || usage.emailVerified || state.hidden || aiPaused) return null;
  if (!AI_ROUTES.some((r) => r.test(pathname))) return null;

  async function resend() {
    setState((s) => ({ ...s, busy: true, message: "" }));

    try {
      await auth.resendVerification();
      setState((s) => ({ ...s, busy: false, message: "Sent - check your inbox." }));
    } catch (err) {
      setState((s) => ({ ...s, busy: false, message: err.message }));
    }
  }

  return (
    <div className="border-b border-amber-200 bg-amber-50">
      <div className="mx-auto flex max-w-6xl flex-wrap items-center gap-x-4 gap-y-2 px-6 py-2.5 text-sm">
        <p className="text-amber-900">
          Verify your email address to switch on the AI features. The link is in your
          welcome email.
        </p>
        <button
          onClick={resend}
          disabled={state.busy}
          className="font-medium text-amber-900 underline hover:text-amber-950 disabled:opacity-60"
        >
          {state.busy ? "Sending..." : "Send a new link"}
        </button>
        {state.message && <span className="text-amber-800">{state.message}</span>}
        <button
          onClick={() => setState((s) => ({ ...s, hidden: true }))}
          className="ml-auto text-amber-800 hover:text-amber-950"
          aria-label="Dismiss"
        >
          Dismiss
        </button>
      </div>
    </div>
  );
}
