'use client';

// Where Stripe sends people after paying. Asks the API to check the
// session with Stripe straight away, then keeps checking for a short while
// in case the payment is still being confirmed.

import { useEffect, useState } from "react";
import Link from "next/link";
import { billing } from "@/lib/api";
import { useAuth } from "@/components/AuthProvider";
import { refreshUsage } from "@/lib/useUsage";
import { PLAN_NAMES } from "@/lib/plans";
import { SUPPORT_EMAIL, supportMailto } from "@/lib/support";

const CHECKS = 10;
const EVERY_MS = 3000;

export default function BillingSuccessPage() {
  const { user, loading } = useAuth();
  const [status, setStatus] = useState(null);
  const [state, setState] = useState("checking"); // checking | done | slow | error
  const [error, setError] = useState("");

  useEffect(() => {
    if (loading || !user) return;

    let active = true;
    let timer = null;
    const sessionId = new URLSearchParams(window.location.search).get("session_id");

    function finish(result) {
      setStatus(result);
      setState("done");
      refreshUsage();
    }

    function check(left) {
      billing
        .status()
        .then((result) => {
          if (!active) return;
          if (result.isPro) return finish(result);
          if (left <= 1) return setState("slow");
          timer = setTimeout(() => check(left - 1), EVERY_MS);
        })
        .catch((err) => {
          if (!active) return;
          setError(err.message);
          setState("error");
        });
    }

    const first = sessionId && /^cs_[A-Za-z0-9_]+$/.test(sessionId)
      ? billing.sync(sessionId)
      : billing.status();

    first
      .then((result) => {
        if (!active) return;
        if (result.isPro) finish(result);
        else timer = setTimeout(() => check(CHECKS), EVERY_MS);
      })
      .catch(() => active && (timer = setTimeout(() => check(CHECKS), EVERY_MS)));

    return () => {
      active = false;
      clearTimeout(timer);
    };
  }, [loading, user]);

  return (
    <div className="mx-auto max-w-xl px-6 py-16 text-center">
      {state === "checking" && (
        <>
          <h1 className="font-serif text-3xl tracking-tight text-slate-900">Confirming your payment…</h1>
          <p className="mt-3 text-slate-600">This usually takes a few seconds.</p>
        </>
      )}

      {state === "done" && (
        <>
          <h1 className="font-serif text-3xl tracking-tight text-slate-900">You&apos;re on Student Pro</h1>
          <p className="mt-3 text-slate-600">
            {PLAN_NAMES[status?.plan] ?? "Student Pro"}
            {status?.planExpiresAtUtc && (
              <>
                {status.plan === "semester_pass" ? ", until " : ", renewing "}
                {new Date(status.planExpiresAtUtc).toLocaleDateString(undefined, {
                  month: "long",
                  day: "numeric",
                  year: "numeric",
                })}
              </>
            )}
            . Your new AI credits are ready, and a receipt is on its way from Stripe.
          </p>
          <div className="mt-6 flex justify-center gap-3">
            <Link
              href="/study"
              className="rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white transition-colors hover:bg-indigo-700"
            >
              Start studying
            </Link>
            <Link
              href="/settings#plan"
              className="rounded-md border border-slate-300 px-4 py-2 text-sm font-medium text-slate-700 hover:bg-slate-50"
            >
              See your plan
            </Link>
          </div>
        </>
      )}

      {state === "slow" && (
        <>
          <h1 className="font-serif text-3xl tracking-tight text-slate-900">Still confirming</h1>
          <p className="mt-3 text-slate-600">
            Stripe hasn&apos;t confirmed the payment yet. Some payment methods take longer. You
            don&apos;t need to pay again: Student Pro switches on by itself once it&apos;s confirmed,
            and Stripe emails you a receipt.
          </p>
          <Link href="/settings#plan" className="mt-6 inline-block text-sm font-medium text-indigo-600 hover:underline">
            Check your plan in Settings
          </Link>
          <p className="mt-4 text-sm text-slate-500">
            Paid and still on Free after an hour? Email{" "}
            <a href={supportMailto("Paid but not upgraded")} className="font-medium text-indigo-600 hover:underline">
              {SUPPORT_EMAIL}
            </a>{" "}
            and we&apos;ll sort it out.
          </p>
        </>
      )}

      {state === "error" && (
        <>
          <h1 className="font-serif text-3xl tracking-tight text-slate-900">Couldn&apos;t check your plan</h1>
          <p className="mt-3 text-slate-600">{error}</p>
          <Link href="/settings#plan" className="mt-6 inline-block text-sm font-medium text-indigo-600 hover:underline">
            Go to Settings
          </Link>
        </>
      )}
    </div>
  );
}
