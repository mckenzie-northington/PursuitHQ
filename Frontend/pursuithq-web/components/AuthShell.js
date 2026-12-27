import Link from "next/link";
import Wordmark from "./Wordmark";
import { SUPPORT_EMAIL } from "@/lib/support";

/**
 * The frame around sign in, register and the two password pages.
 *
 * On a wide screen it is a split: a dark green panel on the left that says what
 * the product is, and the form on the right. On a phone the panel is dropped and
 * the logo moves above the form, because a half-screen of branding in front of a
 * password box is just scrolling.
 *
 * The panel's colors are written as explicit values on purpose. It is the same
 * green in light and dark mode, and the palette remap in globals.css only
 * touches named utilities, so arbitrary values are left alone.
 */
export default function AuthShell({ title, subtitle, wide = false, children }) {
  return (
    <div className="grid min-h-screen grid-cols-[minmax(0,1fr)] lg:grid-cols-[minmax(0,5fr)_minmax(0,7fr)]">
      <aside
        className="relative hidden flex-col justify-between overflow-hidden bg-indigo-900 px-10 py-10 text-[#eef3ef] lg:flex xl:px-14"
        style={{
          // Faint ruled lines, like a page from a notebook.
          backgroundImage:
            "repeating-linear-gradient(to bottom, transparent 0, transparent 31px, rgb(238 243 239 / 0.06) 31px, rgb(238 243 239 / 0.06) 32px)",
        }}
      >
        <Link href="/" className="self-start">
          <Wordmark inverted />
        </Link>

        <div className="max-w-md">
          <p className="font-serif text-4xl leading-[1.15] tracking-tight xl:text-[2.75rem]">
            Every class, deadline and draft, kept in one place.
          </p>

          <ul className="mt-10 space-y-3 text-sm text-[#b9cdc2]">
            <li className="flex gap-3">
              <span className="mt-2 h-px w-5 shrink-0 bg-[#76b99c]" />
              Your timetable and due dates on one calendar
            </li>
            <li className="flex gap-3">
              <span className="mt-2 h-px w-5 shrink-0 bg-[#76b99c]" />
              Flashcards and practice tests from your own notes
            </li>
            <li className="flex gap-3">
              <span className="mt-2 h-px w-5 shrink-0 bg-[#76b99c]" />
              A resume that is ready when the semester ends
            </li>
          </ul>
        </div>

        <p className="text-xs text-[#8fac9e]">
          <Link href="/privacy" className="hover:text-[#eef3ef]">
            Privacy
          </Link>
          <span className="mx-2">·</span>
          <Link href="/terms" className="hover:text-[#eef3ef]">
            Terms
          </Link>
          <span className="mx-2">·</span>
          <Link href="/refunds" className="hover:text-[#eef3ef]">
            Refunds
          </Link>
          <span className="mx-2">·</span>
          <a href={`mailto:${SUPPORT_EMAIL}`} className="hover:text-[#eef3ef]">
            {SUPPORT_EMAIL}
          </a>
        </p>
      </aside>

      <div className="flex items-center justify-center bg-white px-6 py-12 sm:px-10">
        <div className={`w-full ${wide ? "max-w-md" : "max-w-sm"}`}>
          <Link href="/" className="mb-10 inline-block lg:hidden">
            <Wordmark />
          </Link>

          <h1 className="font-serif text-3xl font-medium tracking-tight text-slate-900">
            {title}
          </h1>
          {subtitle && <p className="mt-2 text-sm text-slate-600">{subtitle}</p>}

          <div className="mt-8">{children}</div>

          {/* The green panel, with these links, is hidden on narrow screens. */}
          <p className="mt-10 text-center text-xs text-slate-500 lg:hidden">
            <Link href="/privacy" className="hover:text-slate-900">Privacy</Link>
            <span className="mx-2">·</span>
            <Link href="/terms" className="hover:text-slate-900">Terms</Link>
            <span className="mx-2">·</span>
            <Link href="/refunds" className="hover:text-slate-900">Refunds</Link>
            <span className="mx-2">·</span>
            <a href={`mailto:${SUPPORT_EMAIL}`} className="hover:text-slate-900">{SUPPORT_EMAIL}</a>
          </p>
        </div>
      </div>
    </div>
  );
}
