'use client';

// ---------------------------------------------------------------------------
// The student's plan, on the dashboard: which one they are on and when it
// renews or ends. Upgrade is offered only to students on Free; anybody already
// paying gets a way to manage what they have instead.
// ---------------------------------------------------------------------------

import { useEffect, useState } from "react";
import Link from "next/link";
import { billing as billingApi } from "@/lib/api";
import { PLAN_NAMES } from "@/lib/plans";

const longDate = (iso) =>
  new Date(iso).toLocaleDateString(undefined, { month: "long", day: "numeric", year: "numeric" });

export default function DashboardPlan() {
  const [status, setStatus] = useState(null);

  useEffect(() => {
    let active = true;

    // A plan card that fails to load is not worth an error on the dashboard:
    // the rest of the page matters more, and settings shows the same thing.
    billingApi
      .status()
      .then((s) => active && setStatus(s))
      .catch(() => {});

    return () => {
      active = false;
    };
  }, []);

  if (!status) return null;

  return (
    <section className="mt-6 flex flex-wrap items-center justify-between gap-4 rounded-xl border border-slate-200 bg-white px-5 py-4">
      <div>
        <p className="text-xs text-slate-500">Your plan</p>
        <p className="mt-0.5 text-sm font-semibold text-slate-900">
          {PLAN_NAMES[status.plan] ?? PLAN_NAMES.free}
        </p>
        <p className="text-xs text-slate-500">{detail(status)}</p>
      </div>

      {status.isPro ? (
        <Link
          href="/settings#plan"
          className="rounded-md border border-slate-300 px-3 py-1.5 text-sm font-medium text-slate-700 transition hover:bg-slate-50"
        >
          Manage plan
        </Link>
      ) : status.enabled && (
        <Link
          href="/pricing"
          className="rounded-md bg-indigo-600 px-3 py-1.5 text-sm font-medium text-white transition hover:bg-indigo-700"
        >
          Upgrade
        </Link>
      )}
    </section>
  );
}

/** One line under the plan's name: what happens next. */
function detail(status) {
  if (!status.isPro && !status.enabled) return "Student Pro is coming soon.";
  if (!status.isPro) return "Limited AI credits. Student Pro gives you more every month.";

  const until = status.planExpiresAtUtc ? longDate(status.planExpiresAtUtc) : null;

  if (status.pastDue) return "Your last payment didn't go through. Update your card in Manage plan.";
  if (status.plan === "semester_pass") return until ? `Runs until ${until}.` : "Active.";
  if (status.cancelAtPeriodEnd) return until ? `Cancelled. Pro until ${until}.` : "Cancelled.";
  return until ? `Renews ${until}.` : "Active.";
}
