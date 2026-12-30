'use client';

// ---------------------------------------------------------------------------
// How many credits are left for one AI feature, shown beside its button.
//
// Small and quiet on purpose. It is there so running out is never a surprise,
// not to nag: the upgrade prompt only appears when a credit is actually
// refused (UpgradeModal).
// ---------------------------------------------------------------------------

import { useAppStatus } from "@/lib/useAppStatus";
import { describeRemaining, useFeatureUsage, useUsage } from "@/lib/useUsage";

/** @param {string} feature  "StudyChat", "StudyTools", "ResumeAi", "JobMatch" or "SyllabusImport". */
export default function UsageBadge({ feature, className = "" }) {
  const { usage } = useUsage();
  const f = useFeatureUsage(feature);
  const { aiPaused } = useAppStatus();

  if (!usage || !f) return null;

  const out = aiPaused || f.remaining === 0 || usage.freeTierPaused || !usage.emailVerified;

  const text = aiPaused
    ? "AI paused for now"
    : !usage.emailVerified
    ? "Verify your email to use AI"
    : usage.freeTierPaused
      ? "Free AI paused this month"
      : describeRemaining(f);

  return (
    <span
      className={`inline-flex items-center rounded-full border px-2 py-0.5 text-xs font-medium ${
        out
          ? "border-amber-300 bg-amber-50 text-amber-800"
          : "border-slate-200 bg-white text-slate-600"
      } ${className}`}
      title={`${f.label}: ${f.used} used of ${f.limit}`}
    >
      {text}
    </span>
  );
}
