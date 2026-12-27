'use client';

// ---------------------------------------------------------------------------
// The landing page.
//
// Until now this route was a nineteen-line redirect: anyone who typed the
// address was sent straight to /login, so the only people who could find out
// what PursuitHQ does were the ones who had already signed up.
//
// It is built from the same palette and type as the app itself - paper
// neutrals, the green, Newsreader for headlines - so the step from here to the
// dashboard does not feel like arriving somewhere else. Because it uses the
// app's named utilities, it also follows the light and dark theme with the rest
// of the app. The one exception is the green band in the middle, which is the
// same green in both modes, like the panel on the sign-in screens; its colors
// are written as explicit values so the dark-mode remap leaves them alone.
//
// Motion is GSAP, scrolling is Lenis, and both are loaded inside an effect so
// neither reaches the server bundle or any other route. Everything about this
// page reads correctly with JavaScript switched off: GSAP animates *from* a
// hidden state, so the resting state is the visible one.
// ---------------------------------------------------------------------------

import { useEffect, useRef } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { getToken } from "@/lib/api";
import Wordmark from "@/components/Wordmark";
import { SUPPORT_EMAIL } from "@/lib/support";

// The green band. Matches the panel in AuthShell.
const BAND = "#12382b";
const BAND_INK = "#eef3ef";
const BAND_INK_2 = "#b9cdc2";
const BAND_LINE = "rgb(238 243 239 / 0.14)";
const BAND_ACCENT = "#a8dcc4";

// Faint ruled lines, like a page from a notebook. A mid-grey at low opacity so
// it shows on paper and on charcoal without needing a dark-mode variant.
const RULED = {
  backgroundImage:
    "repeating-linear-gradient(to bottom, transparent 0, transparent 31px, rgb(120 115 106 / 0.13) 31px, rgb(120 115 106 / 0.13) 32px)",
};

const FEATURES = [
  {
    title: "Courses and schedule",
    body:
      "Add each class with the days and times it meets. It fills in your "
      + "calendar from there, so the timetable only gets typed once.",
  },
  {
    title: "Assignments and reminders",
    body:
      "Every assignment belongs to a course and has a due date. Choose how far "
      + "ahead you want warning - a week out, the night before, or both.",
  },
  {
    title: "One calendar",
    body:
      "Classes, deadlines, events and reminders in the same month, week or day "
      + "view. Nothing lives in a second app you forget to check.",
  },
  {
    title: "Study tools",
    body:
      "Upload your notes and slides, then turn them into flashcards, practice "
      + "quizzes and study guides. Ask questions about your own material.",
  },
  {
    title: "Students and messaging",
    body:
      "Find people at your school, connect, and message them directly or in "
      + "groups - with files, replies and reactions.",
  },
  {
    title: "Resume",
    body:
      "Build it, check its formatting, and match it against a job description "
      + "to see what you are missing before you send it.",
  },
];

const STEPS = [
  {
    n: "1",
    title: "Add your courses",
    body:
      "Name, professor, and when each one meets. Two minutes at the start of "
      + "the semester.",
  },
  {
    n: "2",
    title: "Add what is due",
    body:
      "Assignments attach to a course and a date. Reminders go out on the "
      + "schedule you pick.",
  },
  {
    n: "3",
    title: "Everything else follows",
    body:
      "The calendar fills in, the dashboard shows what is next, and your "
      + "material is there when you sit down to study.",
  },
];

const PROMISES = [
  {
    title: "Your coursework is not training data",
    body:
      "The AI features run on a paid plan specifically because the free tier "
      + "lets the provider use what is submitted to improve their products. "
      + "Your notes are yours.",
  },
  {
    title: "Delete means delete",
    body:
      "Your account, files and coursework are destroyed. The one exception - "
      + "messages you already sent to other people stay in their conversations, "
      + "unattributed - is written plainly in the privacy policy rather than "
      + "buried.",
  },
  {
    title: "You are not discoverable by default",
    body:
      "Other students cannot find you unless you switch it on. Search never "
      + "matches on your email address.",
  },
  {
    title: "Policies you can actually read",
    body:
      "The privacy policy and terms are written in plain language, name every "
      + "company that touches your data, and say what is still missing.",
  },
];

// What the preview in the hero shows. Made up, but shaped like real data so
// the preview reads as the actual dashboard rather than a mood board.
const PREVIEW_TODAY = [
  { time: "9 AM", title: "Operating Systems", detail: "Class · Room 214", color: "#0ea5e9" },
  { time: "11 AM", title: "Calculus II", detail: "Class · Hall B", color: "#f59e0b" },
  { time: "2 PM", title: "Study group", detail: "Event · Library, 3rd floor", color: "#2b7e60" },
];

const PREVIEW_DUE = [
  { title: "Operating Systems lab 4", detail: "CS 3305 · due tomorrow", done: false },
  { title: "Problem set 9", detail: "MATH 2202 · due Thu", done: false },
  { title: "Reading response", detail: "ENGL 1102 · due Fri", done: true },
];

// transition-colors, not transition: plain `transition` also covers opacity
// and transform, which GSAP animates on the hero buttons. The two fight, and
// the buttons were left invisible.
const primaryButton =
  "rounded-md bg-indigo-600 px-5 py-2.5 text-sm font-medium text-white transition-colors hover:bg-indigo-700";
const secondaryButton =
  "rounded-md border border-slate-300 bg-white px-5 py-2.5 text-sm font-medium text-slate-900 transition-colors hover:bg-slate-50";

export default function Landing() {
  const router = useRouter();
  const root = useRef(null);

  // Somebody already signed in has no use for the sales pitch.
  useEffect(() => {
    if (getToken()) router.replace("/dashboard");
  }, [router]);

  useEffect(() => {
    // Respected before anything else. Smooth scrolling and motion are the two
    // things this setting exists to turn off, and a landing page is not worth
    // making somebody ill over.
    const still = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
    if (still) return;

    let lenis;
    let frame;
    let cleanup = () => {};

    // Set by the cleanup below. The imports are async, so the effect can be
    // torn down before they arrive - React does exactly that in development,
    // mounting every effect twice. Without this check the first run would
    // still start its timeline afterwards, the second run's `from` tweens
    // would capture that half-faded state as their end point, and the hero
    // would freeze at partial opacity.
    let cancelled = false;

    (async () => {
      const [{ default: Lenis }, { gsap }, { ScrollTrigger }] = await Promise.all([
        import("lenis"),
        import("gsap"),
        import("gsap/ScrollTrigger"),
      ]);

      if (cancelled) return;

      gsap.registerPlugin(ScrollTrigger);

      lenis = new Lenis({ duration: 1.05, smoothWheel: true });

      // Lenis drives the scroll position, so ScrollTrigger has to be told when
      // it moves - otherwise reveals fire against a scroll value that is no
      // longer true.
      lenis.on("scroll", ScrollTrigger.update);

      const raf = (time) => {
        lenis.raf(time);
        frame = requestAnimationFrame(raf);
      };
      frame = requestAnimationFrame(raf);

      const ctx = gsap.context(() => {
        gsap.timeline({ defaults: { ease: "power3.out" } })
          .from("[data-hero-eyebrow]", { y: 14, opacity: 0, duration: 0.5 })
          .from("[data-hero-line]", { y: 30, opacity: 0, duration: 0.7, stagger: 0.08 }, "-=0.25")
          .from("[data-hero-sub]", { y: 18, opacity: 0, duration: 0.6 }, "-=0.4")
          .from("[data-hero-cta]", { y: 14, opacity: 0, duration: 0.5, stagger: 0.08 }, "-=0.35")
          .from("[data-hero-panel]", { y: 36, opacity: 0, duration: 0.9 }, "-=0.5");

        // Everything below the fold arrives as it is reached. `from` rather
        // than `to`, so the resting state is visible and nothing is stranded
        // invisible if a trigger never fires.
        gsap.utils.toArray("[data-reveal]").forEach((el) => {
          gsap.from(el, {
            y: 26,
            opacity: 0,
            duration: 0.7,
            ease: "power3.out",
            scrollTrigger: { trigger: el, start: "top 86%" },
          });
        });
      }, root);

      cleanup = () => {
        ctx.revert();
        ScrollTrigger.getAll().forEach((t) => t.kill());
      };
    })();

    return () => {
      cancelled = true;
      cleanup();
      if (frame) cancelAnimationFrame(frame);
      if (lenis) lenis.destroy();
    };
  }, []);

  return (
    <div ref={root} className="bg-slate-50 text-slate-900">
      {/* Lenis needs these three rules and ships them in a stylesheet. Three
          lines inline beats an import that has moved between package versions. */}
      <style>{`
        html.lenis, html.lenis body { height: auto; }
        .lenis.lenis-smooth { scroll-behavior: auto !important; }
        .lenis.lenis-stopped { overflow: hidden; }
      `}</style>

      {/* ---------------------------------------------------------------- nav */}
      <header className="border-b border-slate-200">
        <div className="mx-auto flex h-16 max-w-6xl items-center justify-between px-5 sm:px-8">
          <Wordmark />

          <nav className="flex items-center gap-1 sm:gap-2">
            <Link
              href="/login"
              className="rounded-md px-3 py-2 text-sm font-medium text-slate-600 transition hover:text-slate-900"
            >
              Sign in
            </Link>
            <Link
              href="/register"
              className="rounded-md bg-indigo-600 px-3.5 py-2 text-sm font-medium text-white transition hover:bg-indigo-700"
            >
              Create account
            </Link>
          </nav>
        </div>
      </header>

      {/* --------------------------------------------------------------- hero */}
      <section className="px-5 pb-20 pt-14 sm:px-8 sm:pt-20 lg:pb-28">
        <div className="mx-auto grid max-w-6xl items-center gap-14 lg:grid-cols-[minmax(0,1fr)_minmax(0,1.1fr)]">
          <div>
            <p
              data-hero-eyebrow
              className="flex items-center gap-3 text-sm font-medium text-indigo-700"
            >
              <span className="h-px w-6 bg-indigo-600" aria-hidden="true" />
              For college students
            </p>

            {/* Steps down at lg, where the hero splits into two columns and
                "Everything a semester" would otherwise break after one word. */}
            <h1 className="mt-6 text-balance font-serif text-5xl font-medium leading-[1.05] tracking-tight sm:text-6xl lg:text-[3.25rem]">
              <span data-hero-line className="block">Everything a semester</span>
              <span data-hero-line className="block">actually consists of.</span>
            </h1>

            <p
              data-hero-sub
              className="mt-6 max-w-lg text-base leading-relaxed text-slate-600 sm:text-lg"
            >
              Courses, deadlines, the notes you study from, the people you study
              with, and the resume you will need at the end of it. One place,
              built for the way a semester actually works.
            </p>

            <div className="mt-9 flex flex-wrap items-center gap-3">
              <Link data-hero-cta href="/register" className={primaryButton}>
                Create your account
              </Link>
              <Link data-hero-cta href="/login" className={secondaryButton}>
                Sign in
              </Link>
            </div>

            <p data-hero-cta className="mt-4 text-sm text-slate-500">
              Free to use. No card, no trial countdown.
            </p>
          </div>

          {/* A representation of the dashboard, drawn in the dashboard's own
              components rather than screenshotted, so it keeps up when the app
              changes. Sits on a ruled sheet, the same motif as the sign-in
              panel. */}
          <div
            data-hero-panel
            className="relative rounded-2xl p-4 sm:p-8"
            style={RULED}
            aria-hidden="true"
          >
            <DashboardPreview />
          </div>
        </div>
      </section>

      {/* ----------------------------------------------------------- features */}
      <section className="border-t border-slate-200 bg-white px-5 py-20 sm:px-8 sm:py-28">
        <div className="mx-auto grid max-w-6xl gap-12 lg:grid-cols-[minmax(0,2fr)_minmax(0,3fr)] lg:gap-20">
          <div data-reveal className="lg:sticky lg:top-12 lg:self-start">
            <h2 className="text-balance font-serif text-4xl font-medium tracking-tight">
              Six things, one login
            </h2>
            <p className="mt-4 text-base leading-relaxed text-slate-600">
              Most of these exist somewhere already - in a notes app, a group
              chat, a folder of slides, a document called resume_final_v3. The
              point is that they stop being in six different places.
            </p>
          </div>

          <dl className="grid gap-x-10 sm:grid-cols-2">
            {FEATURES.map((f) => (
              <div key={f.title} data-reveal className="border-t border-slate-200 py-6">
                <dt className="font-serif text-xl font-medium">{f.title}</dt>
                <dd className="mt-2 text-sm leading-relaxed text-slate-600">{f.body}</dd>
              </div>
            ))}
          </dl>
        </div>
      </section>

      {/* -------------------------------------------------------------- steps */}
      <section className="border-t border-slate-200 px-5 py-20 sm:px-8 sm:py-28">
        <div className="mx-auto max-w-6xl">
          <h2
            data-reveal
            className="max-w-2xl text-balance font-serif text-4xl font-medium tracking-tight"
          >
            It takes about five minutes to set up
          </h2>

          <ol className="mt-12 grid gap-10 sm:grid-cols-3 sm:gap-8">
            {STEPS.map((s) => (
              <li key={s.n} data-reveal className="border-t-2 border-indigo-600 pt-5">
                <p className="font-serif text-4xl leading-none text-indigo-600">{s.n}</p>
                <h3 className="mt-4 text-lg font-semibold">{s.title}</h3>
                <p className="mt-2 text-sm leading-relaxed text-slate-600">{s.body}</p>
              </li>
            ))}
          </ol>
        </div>
      </section>

      {/* ------------------------------------------------------------ promises */}
      <section
        className="px-5 py-20 sm:px-8 sm:py-28"
        style={{
          background: BAND,
          color: BAND_INK,
          backgroundImage:
            "repeating-linear-gradient(to bottom, transparent 0, transparent 31px, rgb(238 243 239 / 0.05) 31px, rgb(238 243 239 / 0.05) 32px)",
        }}
      >
        <div className="mx-auto max-w-6xl">
          <div data-reveal className="max-w-2xl">
            <h2 className="text-balance font-serif text-4xl font-medium tracking-tight">
              What happens to your data
            </h2>
            <p className="mt-4 text-base leading-relaxed" style={{ color: BAND_INK_2 }}>
              You are being asked to put your coursework, your messages and your
              resume in one place. That deserves specifics rather than a badge.
            </p>
          </div>

          <div className="mt-12 grid gap-x-12 sm:grid-cols-2">
            {PROMISES.map((p) => (
              <div
                key={p.title}
                data-reveal
                className="border-t py-6"
                style={{ borderColor: BAND_LINE }}
              >
                <h3 className="font-serif text-xl font-medium">{p.title}</h3>
                <p className="mt-2 text-sm leading-relaxed" style={{ color: BAND_INK_2 }}>
                  {p.body}
                </p>
              </div>
            ))}
          </div>

          <p data-reveal className="mt-8 text-sm" style={{ color: BAND_INK_2 }}>
            Read the{" "}
            <Link href="/privacy" className="underline underline-offset-2" style={{ color: BAND_ACCENT }}>
              privacy policy
            </Link>{" "}
            and{" "}
            <Link href="/terms" className="underline underline-offset-2" style={{ color: BAND_ACCENT }}>
              terms
            </Link>{" "}
            before you sign up, not after.
          </p>
        </div>
      </section>

      {/* ----------------------------------------------------------- final cta */}
      <section className="px-5 py-24 sm:px-8 sm:py-32">
        <div data-reveal className="mx-auto max-w-2xl text-center">
          <h2 className="text-balance font-serif text-4xl font-medium tracking-tight sm:text-5xl">
            Start with one course
          </h2>
          <p className="mx-auto mt-4 max-w-lg text-base leading-relaxed text-slate-600">
            Add the class you are most behind in. If it is not useful by the end
            of the week, delete your account - it takes one click and everything
            goes with it.
          </p>

          <div className="mt-8 flex flex-wrap items-center justify-center gap-3">
            <Link href="/register" className={primaryButton}>
              Create your account
            </Link>
            <Link href="/login" className={secondaryButton}>
              I already have one
            </Link>
          </div>
        </div>
      </section>

      {/* ------------------------------------------------------------- footer */}
      <footer className="border-t border-slate-200 px-5 py-10 sm:px-8">
        <div className="mx-auto flex max-w-6xl flex-col gap-4 sm:flex-row sm:items-center sm:justify-between">
          <Wordmark />

          <nav className="flex flex-wrap gap-x-6 gap-y-2 text-sm text-slate-500">
            <Link href="/privacy" className="transition hover:text-slate-900">Privacy</Link>
            <Link href="/terms" className="transition hover:text-slate-900">Terms</Link>
            <Link href="/pricing" className="transition hover:text-slate-900">Pricing</Link>
            <Link href="/refunds" className="transition hover:text-slate-900">Refunds</Link>
            <Link href="/support" className="transition hover:text-slate-900">Report a problem</Link>
            <Link href="/login" className="transition hover:text-slate-900">Sign in</Link>
            <a href={`mailto:${SUPPORT_EMAIL}`} className="transition hover:text-slate-900">{SUPPORT_EMAIL}</a>
          </nav>
        </div>
      </footer>
    </div>
  );
}

/**
 * A small version of the real dashboard: the greeting, the figures, today's
 * timeline and the week's assignments, in the same styles the dashboard uses.
 */
function DashboardPreview() {
  return (
    <div className="overflow-hidden rounded-xl border border-slate-200 bg-white shadow-[0_24px_60px_-28px_rgb(29_28_25/0.35)]">
      <div className="flex flex-wrap items-end justify-between gap-4 border-b border-slate-100 px-5 py-5">
        <div>
          <p className="text-xs text-slate-500">Tuesday, September 8</p>
          <p className="mt-0.5 font-serif text-2xl font-medium tracking-tight">Good morning, Alex</p>
        </div>
        <div className="flex gap-6">
          <PreviewStat value="4" label="Open" />
          <PreviewStat value="5" label="Courses" />
        </div>
      </div>

      <div className="grid sm:grid-cols-2">
        <div className="px-5 py-4">
          <p className="text-xs font-semibold">Today</p>
          <ol className="mt-3 space-y-3">
            {PREVIEW_TODAY.map((item) => (
              <li key={item.title} className="grid grid-cols-[3rem_minmax(0,1fr)] gap-2">
                <span className="text-[11px] font-medium text-slate-500">{item.time}</span>
                <span className="min-w-0 border-l-2 pl-2.5" style={{ borderColor: item.color }}>
                  <span className="block truncate text-xs font-medium">{item.title}</span>
                  <span className="block truncate text-[11px] text-slate-500">{item.detail}</span>
                </span>
              </li>
            ))}
          </ol>
        </div>

        <div className="border-t border-slate-100 px-5 py-4 sm:border-l sm:border-t-0">
          <p className="text-xs font-semibold">Due this week</p>
          <ul className="mt-1 divide-y divide-slate-100">
            {PREVIEW_DUE.map((item) => (
              <li key={item.title} className="flex items-start gap-2.5 py-2">
                <span
                  className={`mt-0.5 flex h-3.5 w-3.5 shrink-0 items-center justify-center rounded-[3px] border ${
                    item.done
                      ? "border-indigo-600 bg-indigo-600 text-white"
                      : "border-slate-400"
                  }`}
                >
                  {item.done && (
                    <svg viewBox="0 0 12 12" className="h-2.5 w-2.5" fill="none" stroke="currentColor" strokeWidth="2.5">
                      <path d="M2.5 6.5l2.5 2.5 4.5-5" strokeLinecap="round" strokeLinejoin="round" />
                    </svg>
                  )}
                </span>
                <span className="min-w-0">
                  <span
                    className={`block truncate text-xs font-medium ${
                      item.done ? "text-slate-400 line-through" : ""
                    }`}
                  >
                    {item.title}
                  </span>
                  <span className="block truncate text-[11px] text-slate-500">{item.detail}</span>
                </span>
              </li>
            ))}
          </ul>
        </div>
      </div>
    </div>
  );
}

function PreviewStat({ value, label }) {
  return (
    <div className="flex flex-col-reverse gap-0.5">
      <span className="text-[11px] text-slate-500">{label}</span>
      <span className="font-serif text-2xl leading-none">{value}</span>
    </div>
  );
}
