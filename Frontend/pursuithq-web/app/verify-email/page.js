'use client';

import { Suspense, useState } from "react";
import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { auth, getToken } from "@/lib/api";
import { refreshUsage } from "@/lib/useUsage";
import AuthShell from "@/components/AuthShell";

export default function VerifyEmailPage() {
  // useSearchParams opts the page into client-side rendering, and Next wants
  // that boundary stated explicitly rather than inferred.
  return (
    <Suspense
      fallback={<div role="status" className="px-6 py-10 text-center text-slate-500">Loading…</div>}
    >
      <VerifyEmail />
    </Suspense>
  );
}

/**
 * Confirms the address from the link in the email.
 *
 * Behind a button rather than on page load. Mail scanners and link previewers
 * open every link in an email automatically; one that verified on sight would
 * be "verified" by a bot that read the inbox, not by the person.
 */
function VerifyEmail() {
  const params = useSearchParams();
  const userId = params.get("userId") ?? "";
  const token = params.get("token") ?? "";

  const [status, setStatus] = useState("ready");
  const [error, setError] = useState("");

  async function confirm() {
    setStatus("busy");
    setError("");

    try {
      await auth.confirmEmail(userId, token);
      setStatus("done");
      refreshUsage();
    } catch (err) {
      setError(err.message);
      setStatus("ready");
    }
  }

  const signedIn = typeof window !== "undefined" && Boolean(getToken());

  return (
    <AuthShell title="Verify your email">
      {!userId || !token ? (
        <div className="space-y-4">
          <p className="text-sm text-slate-700">
            This link is missing part of itself. Copy the whole link from the email, or
            sign in and send a new one from Settings.
          </p>
          <Link
            href="/login"
            className="block text-center text-sm font-medium text-indigo-600 hover:underline"
          >
            Sign in
          </Link>
        </div>
      ) : status === "done" ? (
        <div className="space-y-4">
          <div role="status" className="rounded-md border border-green-200 bg-green-50 px-3 py-2 text-sm text-green-700">
            Your email is verified. The AI study tools are switched on.
          </div>
          <Link
            href={signedIn ? "/dashboard" : "/login"}
            className="block rounded-md bg-indigo-600 px-4 py-2 text-center text-sm font-medium text-white transition hover:bg-indigo-700"
          >
            {signedIn ? "Go to your dashboard" : "Sign in"}
          </Link>
        </div>
      ) : (
        <div className="space-y-4">
          {error && (
            <p role="alert" className="rounded-md border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700">
              {error}
            </p>
          )}
          <p className="text-sm text-slate-700">
            Confirm that this is your email address to switch on the AI study tools.
          </p>
          <button
            onClick={confirm}
            disabled={status === "busy"}
            className="w-full rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white transition hover:bg-indigo-700 disabled:opacity-60"
          >
            {status === "busy" ? "Verifying..." : "Verify my email"}
          </button>
        </div>
      )}
    </AuthShell>
  );
}
