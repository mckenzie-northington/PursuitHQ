'use client';

// ---------------------------------------------------------------------------
// The "Plan & AI credits" section of settings: which plan, whether the email
// is verified, and every AI feature's credits with when they come back.
// ---------------------------------------------------------------------------

import { useState } from "react";
import { auth } from "@/lib/api";
import { formatResetDate, useUsage } from "@/lib/useUsage";

const PLAN_NAMES = {
  free: "Free",
  pro_monthly: "Student Pro (monthly)",
  semester_pass: "Student Pro (Semester Pass)",
};

export default function PlanCredits({ card }) {
  const { usage, loading, error } = useUsage();
  const [resend, setResend] = useState({ busy: false, message: "" });

  async function sendVerification() {
    setResend({ busy: true, message: "" });

    try {
      await auth.resendVerification();
      setResend({ busy: false, message: "Sent. Check your inbox for the link." });
    } catch (err) {
      setResend({ busy: false, message: err.message });
    }
  }

  return (
    <section id="plan" className={`mt-6 ${card}`}>
      <h2 className="font-medium text-slate-900">Plan &amp; AI credits</h2>

      {!usage ? (
        <p className="mt-2 text-sm text-slate-500">
          {loading ? "Loading..." : error || "Could not load your credits."}
        </p>
      ) : (
        <>
          <p className="mt-1 text-sm text-slate-600">
            You are on <span className="font-medium text-slate-900">{PLAN_NAMES[usage.plan] ?? "Free"}</span>
            {usage.isPro && usage.planExpiresAtUtc && (
              <> until {new Date(usage.planExpiresAtUtc).toLocaleDateString()}</>
            )}
            . Courses, calendar, assignments and group chats are free on every plan.
          </p>

          {!usage.emailVerified && (
            <div className="mt-4 rounded-md border border-amber-200 bg-amber-50 px-4 py-3 text-sm">
              <p className="text-amber-900">
                Your email is not verified yet, so AI credits cannot be used.
              </p>
              <button
                onClick={sendVerification}
                disabled={resend.busy}
                className="mt-2 font-medium text-amber-900 underline disabled:opacity-60"
              >
                {resend.busy ? "Sending..." : "Send a verification link"}
              </button>
              {resend.message && <p className="mt-1 text-amber-800">{resend.message}</p>}
            </div>
          )}

          {usage.freeTierPaused && (
            <p className="mt-4 rounded-md border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-900">
              Free AI is paused for the rest of this month because a lot of students have
              been using it. It comes back on the 1st.
            </p>
          )}

          <ul className="mt-4 divide-y divide-slate-100 rounded-md border border-slate-200">
            {usage.features.map((f) => (
              <li key={f.feature} className="flex items-center justify-between gap-4 px-4 py-3">
                <div>
                  <p className="text-sm font-medium capitalize text-slate-900">{f.label}</p>
                  <p className="text-xs text-slate-500">
                    {f.period === "Lifetime"
                      ? "One-time free allowance"
                      : `Resets ${formatResetDate(f.resetsAtUtc)}`}
                  </p>
                </div>
                <p className="text-sm text-slate-700">
                  <span className="font-medium text-slate-900">{f.remaining}</span> of {f.limit} left
                </p>
              </li>
            ))}
          </ul>

          {!usage.isPro && (
            <p className="mt-4 text-sm text-slate-600">
              Student Pro, with far more AI every month, is coming soon.
            </p>
          )}
        </>
      )}
    </section>
  );
}
