'use client';

// ---------------------------------------------------------------------------
// The footer on every page inside the app: the policies, and where to write.
//
// The policies have to be one click away wherever somebody is - that is what
// makes them a promise rather than a document - and so does the support
// address the terms and refund policy keep pointing at.
//
// Not shown where a page already has its own (the home page, the sign-in
// pages' green panel), or where it would push a full-height layout off the
// screen (messages).
// ---------------------------------------------------------------------------

import Link from "next/link";
import { usePathname } from "next/navigation";
import { SUPPORT_EMAIL } from "@/lib/support";

const OWN_FOOTER = [
  "/login",
  "/register",
  "/forgot-password",
  "/reset-password",
  "/verify-email",
  "/unsubscribe",
  "/invite/",
  "/messages",
];

export const POLICY_LINKS = [
  { href: "/privacy", label: "Privacy" },
  { href: "/terms", label: "Terms" },
  { href: "/refunds", label: "Refunds" },
  { href: "/pricing", label: "Pricing" },
  { href: "/support", label: "Report a problem" },
];

export default function SiteFooter() {
  const pathname = usePathname() || "/";

  if (pathname === "/" || OWN_FOOTER.some((p) => pathname === p || pathname.startsWith(p.endsWith("/") ? p : `${p}/`))) {
    return null;
  }

  return (
    <footer className="mt-16 border-t border-slate-200 px-6 py-8">
      <div className="mx-auto flex max-w-5xl flex-col gap-3 text-sm text-slate-500 sm:flex-row sm:items-center sm:justify-between">
        <nav aria-label="Policies" className="flex flex-wrap gap-x-5 gap-y-2">
          {POLICY_LINKS.map((link) => (
            <Link key={link.href} href={link.href} className="transition hover:text-slate-900">
              {link.label}
            </Link>
          ))}
        </nav>

        <a href={`mailto:${SUPPORT_EMAIL}`} className="transition hover:text-slate-900">
          {SUPPORT_EMAIL}
        </a>
      </div>
    </footer>
  );
}
