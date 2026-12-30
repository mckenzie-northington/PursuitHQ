'use client';

// What Student Pro costs and what it includes. Public, so it can be read
// before signing up; buying needs an account.

import { useEffect, useState } from "react";
import Link from "next/link";
import { billing } from "@/lib/api";
import { useAuth } from "@/components/AuthProvider";
import { CREDIT_REFILLS, PLAN_LIMITS, PRO_MONTHLY, SEMESTER_PASS } from "@/lib/plans";
import { useAppStatus } from "@/lib/useAppStatus";
import { SUPPORT_EMAIL, supportMailto } from "@/lib/support";

export default function PricingPage() {
  const { user, loading } = useAuth();
  const { billingOpen, aiPaused } = useAppStatus();
  const [status, setStatus] = useState(null);
  const [busy, setBusy] = useState("");
  const [error, setError] = useState("");
  const [canceled, setCanceled] = useState(false);
  // California's automatic renewal law wants consent to the renewal terms
  // themselves, next to the button - not folded into "I agree to the terms".
  const [renewalAgreed, setRenewalAgreed] = useState(false);
  const [guardianAgreed, setGuardianAgreed] = useState(false);

  useEffect(() => {
    if (loading) return;
    let active = true;

    // Read once from the address: Stripe sends people back here with
    // ?canceled=1 when they leave checkout.
    Promise.resolve(new URLSearchParams(window.location.search).get("canceled") === "1").then(
      (left) => active && setCanceled(left)
    );

    if (user) {
      billing
        .status()
        .then((result) => active && setStatus(result))
        .catch((err) => active && setError(err.message));
    }

    return () => {
      active = false;
    };
  }, [loading, user]);

  const needsGuardian = status?.needsGuardianPermission ?? false;

  async function buy(plan) {
    setBusy(plan);
    setError("");

    try {
      const { url } = await billing.checkout(plan, {
        agreedToAutoRenewal: plan === "monthly" && renewalAgreed,
        hasGuardianPermission: needsGuardian && guardianAgreed,
      });
      // Stripe's hosted checkout, on Stripe's own site.
      window.location.assign(url);
    } catch (err) {
      setError(err.message);
      setBusy("");
    }
  }

  // Signed in, the caller's own status decides; before that, the public one.
  const enabled = user ? status?.enabled ?? billingOpen : billingOpen;
  const isPro = status?.isPro ?? false;

  return (
    <div className="mx-auto max-w-4xl px-6 py-10">
      <h1 className="font-serif text-3xl tracking-tight text-slate-900">Student Pro</h1>
      <p className="mt-2 max-w-2xl text-slate-600">
        {enabled
          ? "Far more AI for studying, every month."
          : "Student Pro is coming soon, with far more AI for studying."}{" "}
        Courses, calendar, assignments and group chats stay free on every plan.
      </p>

      {aiPaused && (
        <p role="status" className="mt-6 rounded-md border border-amber-200 bg-amber-50 px-3 py-2 text-sm text-amber-900">
          AI features are paused for now and will be back later. The rest of PursuitHQ works as usual.
        </p>
      )}

      {canceled && (
        <p className="mt-6 rounded-md border border-slate-200 bg-slate-50 px-3 py-2 text-sm text-slate-700">
          Checkout was cancelled. Nothing was charged.
        </p>
      )}

      {error && (
        <p role="alert" className="mt-6 rounded-md border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700">
          {error}
        </p>
      )}

      {isPro && (
        <p role="status" className="mt-6 rounded-md border border-emerald-200 bg-emerald-50 px-3 py-2 text-sm text-emerald-800">
          You already have Student Pro.{" "}
          <Link href="/settings#plan" className="font-medium underline">
            See your plan
          </Link>
        </p>
      )}

      {/* Under 18, or a date of birth not given yet. Shown before the
          buttons, not buried in the agreement line under them. */}
      {!isPro && enabled && needsGuardian && (
        <div className="mt-6 rounded-md border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-900">
          <p>
            You&apos;re under 18, so ask a parent or guardian before you buy, and have them pay or
            agree to the payment.
          </p>
          <label className="mt-3 flex items-start gap-2 font-medium">
            <input
              type="checkbox"
              checked={guardianAgreed}
              onChange={(e) => setGuardianAgreed(e.target.checked)}
              className="mt-0.5 h-4 w-4 shrink-0 accent-indigo-600"
            />
            <span>A parent or guardian has given me permission to buy Student Pro.</span>
          </label>
        </div>
      )}

      <div className="mt-8 grid gap-4 md:grid-cols-2">
        {[PRO_MONTHLY, SEMESTER_PASS].map((offer) => (
          <div key={offer.plan} className="flex flex-col rounded-xl border border-slate-200 bg-white p-6">
            <p className="text-sm font-medium text-slate-500">
              {offer.name}
            </p>
            <p className="mt-2">
              {enabled ? (
                <>
                  <span className="text-3xl font-semibold text-slate-900">{offer.price}</span>{" "}
                  <span className="text-slate-600">{offer.per}</span>
                </>
              ) : (
                <span className="text-3xl font-semibold text-slate-900">Coming soon</span>
              )}
            </p>
            {enabled && (
              <p className="mt-1 text-xs text-slate-500">Plus sales tax where it applies, shown at checkout.</p>
            )}
            <p className="mt-3 flex-1 text-sm text-slate-600">{enabled ? offer.note : offer.soon}</p>

            {!enabled ? null : !user ? (
              <Link
                href="/register"
                className="mt-5 rounded-md bg-indigo-600 px-4 py-2 text-center text-sm font-medium text-white transition-colors hover:bg-indigo-700"
              >
                Create a free account first
              </Link>
            ) : (
              <>
              {offer.plan === "monthly" ? (
                <label className="mt-4 flex items-start gap-2 text-xs leading-relaxed text-slate-600">
                  <input
                    type="checkbox"
                    checked={renewalAgreed}
                    onChange={(e) => setRenewalAgreed(e.target.checked)}
                    className="mt-0.5 h-4 w-4 shrink-0 accent-indigo-600"
                  />
                  <span>
                    I agree that Student Pro is {PRO_MONTHLY.price} a month plus any sales tax,
                    charged automatically every month until I cancel. I can cancel any time in
                    Settings → Plan &amp; AI credits → Manage billing, and I keep Student Pro until
                    the end of the month I paid for.
                  </span>
                </label>
              ) : (
                <p className="mt-4 text-xs leading-relaxed text-slate-600">
                  One payment of {SEMESTER_PASS.price} plus any sales tax. It does not renew and
                  you will not be charged again.
                </p>
              )}
              <button
                onClick={() => buy(offer.plan)}
                disabled={
                  !status ||
                  isPro ||
                  busy !== "" ||
                  (needsGuardian && !guardianAgreed) ||
                  (offer.plan === "monthly" && !renewalAgreed)
                }
                className="mt-5 rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white transition-colors hover:bg-indigo-700 disabled:opacity-50"
              >
                {busy === offer.plan
                  ? "Opening checkout..."
                  : !status
                    ? "Loading..."
                    : offer.plan === "monthly"
                      ? "Subscribe monthly"
                      : "Buy Student Pro Semester"}
              </button>
              </>
            )}
          </div>
        ))}
      </div>

      <div className="mt-10 overflow-x-auto rounded-xl border border-slate-200 bg-white">
        <table className="w-full text-left text-sm">
          <thead className="border-b border-slate-200 bg-slate-50 text-slate-600">
            <tr>
              <th className="px-4 py-3 font-medium">AI feature</th>
              <th className="px-4 py-3 font-medium">Free</th>
              <th className="px-4 py-3 font-medium">Student Pro</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100">
            {PLAN_LIMITS.map((row) => (
              <tr key={row.label}>
                <td className="px-4 py-3 text-slate-900">{row.label}</td>
                <td className="px-4 py-3 text-slate-600">{row.free}</td>
                <td className="px-4 py-3 text-slate-900">{row.pro}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      {enabled && <p className="mt-3 text-sm text-slate-700">{CREDIT_REFILLS}</p>}

      {enabled && <p className="mt-6 text-sm text-slate-600">
        By buying Student Pro you agree to the{" "}
        <Link href="/terms" className="font-medium text-indigo-600 hover:underline">
          Terms of Service
        </Link>{" "}
        and the{" "}
        <Link href="/refunds" className="font-medium text-indigo-600 hover:underline">
          Refund and Cancellation Policy
        </Link>
        . If you are under 18, you can still buy it with a parent or guardian&apos;s permission.
        Monthly plans renew every month until you cancel, which you can do any time in Settings →
        Plan &amp; AI credits → Manage billing. Not happy with your first purchase? Ask for a full
        refund within 7 days.
      </p>}

      <p className="mt-3 text-xs text-slate-500">
        Free AI amounts are one-time and don&apos;t refill each month. They need a verified email. Payments are handled by Stripe; PursuitHQ never sees
        your card. Questions about a payment:{" "}
        <a href={supportMailto("Billing question")} className="font-medium text-indigo-600 hover:underline">
          {SUPPORT_EMAIL}
        </a>
        .
      </p>
    </div>
  );
}
