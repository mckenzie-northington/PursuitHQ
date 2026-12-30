'use client';

// ---------------------------------------------------------------------------
// "AI is paused", on the pages that have AI features, so nobody types out a
// problem before finding out. Nothing here can be dismissed: it is the reason
// the buttons below it do not work.
// ---------------------------------------------------------------------------

import { usePathname } from "next/navigation";
import { useAuth } from "@/components/AuthProvider";
import { AI_ROUTES } from "@/components/VerifyEmailBanner";
import { useAppStatus } from "@/lib/useAppStatus";

export default function AiPausedBanner() {
  const { user } = useAuth() ?? {};
  const pathname = usePathname();
  const { aiPaused } = useAppStatus();

  if (!user || !aiPaused || !AI_ROUTES.some((r) => r.test(pathname))) return null;

  return (
    <div role="status" className="border-b border-amber-200 bg-amber-50">
      <p className="mx-auto max-w-6xl px-6 py-2.5 text-sm text-amber-900">
        AI features are paused for now and will be back later. Everything you&apos;ve already made is
        still here.
      </p>
    </div>
  );
}
