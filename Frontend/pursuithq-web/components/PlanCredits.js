'use client';

// ---------------------------------------------------------------------------
// The "Plan & AI credits" section of settings: which plan, whether the email
// is verified, and every AI feature's credits with when they come back.
// ---------------------------------------------------------------------------

import { useEffect, useState } from "react";
import Link from "next/link";
import { auth, billing as billingApi } from "@/lib/api";
import { formatResetDate, useUsage } from "@/lib/useUsage";
import { PLAN_NAMES } from "@/lib/plans";
import { useAppStatus } from "@/lib/useAppStatus";
import { SUPPORT_EMAIL, supportMailto } from "@/lib/support";

const longDate = (iso) =>
  new Date(iso).toLocaleDateString(undefined, { month: "long", day: "numeric", year: "numeric" });

export default function PlanCredits({ card }) {
  const { usage, loading, error } = useUsage();
  const { aiPaused } = useAppStatus();
  const [resend, setResend] = useState({ busy: false, message: "" });
  const [billing, setBilling] = useState(null);
  const [portal, setPortal] = useState({ busy: false, error: "" });

  useEffect(() => {
    let active = true;
    billingApi
      .status()
      .then((result) => active && setBilling(result))
      .catch(() => {});
    return () => {
      active = false;
    };
  }, []);

  async function openPortal() {
    setPortal({ busy: true, error: "" });

    try {
      const { url } = await billingApi.portal();
      // Stripe's customer portal: cards, invoices, cancelling.
      window.location.assign(url);
    } catch (err) {
      setPortal({ busy: false, error: err.message });
    }
  }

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
              <>
                {usage.plan === "pro_monthly" && !billing?.cancelAtPeriodEnd ? ", renewing " : " until "}
                {longDate(usage.planExpiresAtUtc)}
              </>
            )}
            . Courses, calendar, assignments and group chats are free on every plan.
          </p>

          {billing?.pastDue && (
            <p className="mt-4 rounded-md border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-900">
              Your last payment didn&apos;t go through. Stripe will try again; update your card in
              Manage billing to keep Student Pro.
            </p>
          )}

          {billing?.cancelAtPeriodEnd && usage.planExpiresAtUtc && (
            <p className="mt-4 rounded-md border border-slate-200 bg-slate-50 px-4 py-3 text-sm text-slate-700">
              Your subscription is cancelled and won&apos;t renew. Student Pro stays on until{" "}
              {longDate(usage.planExpiresAtUtc)}.
            </p>
          )}

          {(billing?.canManage || (billing?.enabled && !usage.isPro)) && (
            <div className="mt-4 flex flex-wrap items-center gap-3">
              {billing.enabled && !usage.isPro && (
                <Link
                  href="/pricing"
                  className="rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white transition-colors hover:bg-indigo-700"
                >
                  Upgrade to Student Pro
                </Link>
              )}
              {billing.canManage && (
                <button
                  onClick={openPortal}
                  disabled={portal.busy}
                  className="rounded-md border border-slate-300 px-4 py-2 text-sm font-medium text-slate-700 hover:bg-slate-50 disabled:opacity-60"
                >
                  {portal.busy ? "Opening..." : "Manage billing"}
                </button>
              )}
              {portal.error && <p role="alert" className="text-sm text-red-700">{portal.error}</p>}
            </div>
          )}

          {!aiPaused && !usage.emailVerified && (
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

          {aiPaused && (
            <p className="mt-4 rounded-md border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-900">
              AI features are paused for now. One-time credits you haven&apos;t used will still be
              here when they come back.
            </p>
          )}

          {!aiPaused && usage.freeTierPaused && (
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
                      ? "One-time, doesn't refill"
                      : f.resetsAtUtc
                        ? `Refills ${formatResetDate(f.resetsAtUtc)}`
                        : "Last set before your plan ends"}
                  </p>
                </div>
                <p className="text-sm text-slate-700">
                  <span className="font-medium text-slate-900">{f.remaining}</span> of {f.limit} left
                </p>
              </li>
            ))}
          </ul>

          {!usage.isPro && billing && !billing.enabled && (
            <p className="mt-4 text-sm text-slate-600">
              Student Pro, with far more AI every month, is coming soon.
            </p>
          )}

          {billing?.enabled && (
            <p className="mt-4 text-xs text-slate-500">
              A problem with a payment, or want a refund? Email{" "}
              <a href={supportMailto("Billing question")} className="font-medium text-indigo-600 hover:underline">
                {SUPPORT_EMAIL}
              </a>{" "}
              with the email address on your account. See the{" "}
              <Link href="/refunds" className="font-medium text-indigo-600 hover:underline">
                refund policy
              </Link>
              .
            </p>
          )}
        </>
      )}
    </section>
  );
}
