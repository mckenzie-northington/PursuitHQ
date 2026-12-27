'use client';

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { assignments as assignmentsApi, dashboard as dashboardApi } from "@/lib/api";
import { useAuth } from "@/components/AuthProvider";
import AssignmentCheckbox from "@/components/calendar/AssignmentCheckbox";
import DashboardPlan from "@/components/DashboardPlan";
import {
  TYPE_LABEL,
  colorOf,
  formatTime,
  fromIso,
  minutesOf,
  timeRangeOf,
} from "@/lib/calendar";

export default function DashboardPage() {
  const { user, loading } = useAuth();

  const [data, setData] = useState(null);
  const [ready, setReady] = useState(false);
  const [error, setError] = useState("");

  const load = useCallback(async () => {
    try {
      setData(await dashboardApi.get());
      setError("");
    } catch (err) {
      setError(err.message);
    } finally {
      setReady(true);
    }
  }, []);

  useEffect(() => {
    if (loading || !user) return;
    load();
  }, [loading, user, load]);

  /**
   * Ticks an assignment off without leaving the page.
   *
   * Updates the screen first and saves after, so the tick is instant. A failed
   * save reloads, which puts the row back where the database says it belongs.
   */
  async function toggle(assignment) {
    const done = assignment.status === 2;
    const next = done ? 0 : 2;

    setData((d) => ({
      ...d,
      dueSoon: d.dueSoon.map((a) =>
        a.id === assignment.id
          ? { ...a, status: next, isOverdue: next === 2 ? false : a.isOverdue }
          : a
      ),
    }));

    try {
      await assignmentsApi.setStatus(assignment.id, next);
    } catch (err) {
      setError(`Could not update "${assignment.title}" — ${err.message}`);
      await load();
    }
  }

  if (loading || !ready) {
    return <div role="status" className="mx-auto max-w-5xl px-6 py-10 text-slate-500">Loading…</div>;
  }

  if (!data) {
    return (
      <div className="mx-auto max-w-5xl px-6 py-10">
        <p className="text-slate-600">{error || "Could not load your dashboard."}</p>
      </div>
    );
  }

  const today = fromIso(data.today);
  const empty =
    data.courses.length === 0 &&
    data.todaysSchedule.length === 0 &&
    data.dueSoon.length === 0;

  // In time order, all-day things first. The API sends them grouped by type,
  // which is fine for a list but wrong for something laid out as a timeline.
  // Course id -> the course's color, for the swatch beside each assignment.
  const courseColor = Object.fromEntries(data.courses.map((c) => [c.id, c.colorHex]));
  const schedule = [...data.todaysSchedule].sort((a, b) => startMinutes(a) - startMinutes(b));

  return (
    <div className="mx-auto max-w-5xl px-6 py-10">
      {/* The greeting sits on a band of brand green that runs the full width
          of the window, and the first cards overlap its lower edge. That one
          step in depth is what stops the page reading as a flat stack of
          equal boxes. */}
      <header className="dash-hero -mt-10 flex flex-wrap items-end justify-between gap-x-10 gap-y-6 pb-20 pt-10">
        <div>
          <p className="text-sm text-[#a7e0c2]">
            {today.toLocaleDateString(undefined, {
              weekday: "long",
              month: "long",
              day: "numeric",
            })}
          </p>
          <h1 className="mt-1 font-serif text-4xl font-medium tracking-tight text-white">
            {greeting()}, {data.firstName}
          </h1>
        </div>

        {!empty && (
          <dl className="flex gap-8">
            <Stat label="Open assignments" value={data.counts.openAssignments} accent={["#6fca9c"]} />
            <Stat
              label="Overdue"
              value={data.counts.overdue}
              alert={data.counts.overdue > 0}
              accent={[data.counts.overdue > 0 ? "#f87171" : "rgb(255 255 255 / 0.3)"]}
            />
            {/* The courses' own colors, side by side: the semester at a glance. */}
            <Stat
              label="Courses"
              value={data.counts.courses}
              accent={data.courses.length > 0 ? data.courses.map((c) => c.colorHex || "#9aa1ae") : ["rgb(255 255 255 / 0.3)"]}
            />
          </dl>
        )}
      </header>

      <div className="relative -mt-12">
      <DashboardPlan />

      {error && (
        <div role="alert" className="mt-6 flex items-start justify-between gap-3 rounded-md border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700">
          <span>{error}</span>
          <button onClick={() => setError("")} className="shrink-0 font-medium">
            Dismiss
          </button>
        </div>
      )}

      {empty ? (
        <div className="mt-8 rounded-xl border border-dashed border-slate-300 bg-white px-6 py-14 text-center">
          <p className="font-serif text-2xl text-slate-900">Nothing here yet</p>
          <p className="mt-2 text-sm text-slate-500">
            Add a course and PursuitHQ has something to work with.
          </p>
          <Link
            href="/courses"
            className="mt-6 inline-block rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white hover:bg-indigo-700"
          >
            Add your first course
          </Link>
        </div>
      ) : (
        <>
          <div className="mt-8 grid grid-cols-1 gap-6 lg:grid-cols-2">
            <Panel title="Today" icon="calendar" href="/calendar" linkLabel="Calendar">
              {schedule.length === 0 ? (
                <Empty>Nothing scheduled.</Empty>
              ) : (
                <ol className="space-y-4">
                  {schedule.map((item) => (
                    <li
                      key={item.id}
                      className="grid grid-cols-[4.75rem_minmax(0,1fr)] items-start gap-3"
                    >
                      <span className="pt-px text-xs font-medium text-slate-500">
                        {startLabel(item)}
                      </span>
                      <div
                        className="min-w-0 border-l-2 pl-3"
                        style={{ borderColor: colorOf(item) }}
                      >
                        <p className="truncate text-sm font-medium text-slate-900">
                          {item.title}
                        </p>
                        <p className="truncate text-xs text-slate-500">
                          {TYPE_LABEL[item.type]}
                          {item.location && ` · ${item.location}`}
                          {` · ${timeRangeOf(item)}`}
                        </p>
                      </div>
                    </li>
                  ))}
                </ol>
              )}
            </Panel>

            <Panel title="Due this week" icon="check" href="/assignments" linkLabel="All assignments">
              {data.dueSoon.length === 0 ? (
                <Empty>Nothing due in the next week.</Empty>
              ) : (
                <ul className="-my-2.5 divide-y divide-slate-100">
                  {data.dueSoon.map((assignment) => {
                    const done = assignment.status === 2;

                    return (
                      <li key={assignment.id} className="flex items-start gap-3 py-2.5">
                        <span className="mt-0.5">
                          <AssignmentCheckbox
                            checked={done}
                            onChange={() => toggle(assignment)}
                          />
                        </span>
                        <div className="min-w-0 flex-1">
                          <p
                            className={`truncate text-sm font-medium ${
                              done ? "text-slate-400 line-through" : "text-slate-900"
                            }`}
                          >
                            {assignment.title}
                          </p>
                          <p className="truncate text-xs text-slate-500">
                            <span
                              className="course-dot mr-1.5"
                              style={{ "--course": courseColor[assignment.courseId] || "#9aa1ae" }}
                              aria-hidden="true"
                            />
                            {assignment.courseName} · {dueLabel(assignment.dueDate, assignment.hasDueTime)}
                          </p>
                        </div>
                        {assignment.isOverdue && !done && (
                          <span className="shrink-0 rounded-md bg-red-50 px-1.5 py-0.5 text-xs font-medium text-red-700">
                            Overdue
                          </span>
                        )}
                      </li>
                    );
                  })}
                </ul>
              )}
            </Panel>
          </div>

          {(data.recentDecks.length > 0 || data.recentTests.length > 0) && (
            <Panel
              icon="cards"
              title="Pick up where you left off"
              href="/study"
              linkLabel="Study"
              className="mt-6"
            >
              <div className="grid gap-3 sm:grid-cols-2">
                {data.recentDecks.map((deck) => (
                  <Tile
                    key={`deck-${deck.id}`}
                    href={`/decks/${deck.id}`}
                    kind="Flashcards"
                    title={deck.title}
                    detail={
                      `${deck.courseName ? `${deck.courseName} · ` : ""}${deck.cardCount} cards · `
                      + (deck.accuracy === null
                        ? "not studied yet"
                        : deck.dueCount > 0
                          ? `${deck.dueCount} due today`
                          : `${deck.accuracy}% right`)
                    }
                  />
                ))}

                {data.recentTests.map((test) => (
                  <Tile
                    key={`test-${test.id}`}
                    href={`/tests/${test.id}`}
                    kind="Practice test"
                    title={test.title}
                    detail={
                      `${test.courseName ? `${test.courseName} · ` : ""}${test.questionCount} questions · `
                      + (test.attemptCount === 0 ? "not taken yet" : `best ${test.bestScore}%`)
                    }
                  />
                ))}
              </div>
            </Panel>
          )}

          <Panel title="Your courses" icon="book" href="/courses" linkLabel="Manage" className="mt-6">
            {data.courses.length === 0 ? (
              <Empty>No courses yet.</Empty>
            ) : (
              <ul className="grid gap-3 sm:grid-cols-2">
                {data.courses.map((course) => (
                  <li key={course.id}>
                    <Link
                      href={`/courses/${course.id}/materials`}
                      className="course-tile relative flex items-center justify-between gap-3 overflow-hidden rounded-lg border border-slate-200 py-3 pl-5 pr-4 transition hover:border-slate-300"
                      style={{ "--course": course.colorHex || "#9aa1ae" }}
                    >
                      {/* The course's own color, as a spine down the left edge. */}
                      <span
                        className="absolute inset-y-0 left-0 w-1"
                        style={{ backgroundColor: course.colorHex || "#9aa1ae" }}
                      />
                      <div className="min-w-0">
                        <p className="truncate text-sm font-medium text-slate-900">
                          {course.name}
                        </p>
                        <p className="truncate text-xs text-slate-500">
                          {course.professor || "No professor listed"}
                        </p>
                      </div>
                      {course.openAssignments > 0 && (
                        <span className="shrink-0 text-xs text-slate-500">
                          {course.openAssignments} open
                        </span>
                      )}
                    </Link>
                  </li>
                ))}
              </ul>
            )}
          </Panel>
        </>
      )}
      </div>
    </div>
  );
}

/** A card with a title bar: the heading on the left, a way to see more on the right. */
function Panel({ title, href, linkLabel, icon, className = "", children }) {
  return (
    <section className={`rounded-xl border border-slate-200 bg-white ${className}`}>
      <div className="flex items-center justify-between border-b border-slate-100 px-5 py-3">
        <h2 className="flex items-center gap-2.5 font-serif text-base text-slate-900">
          {icon && (
            <span className="flex h-7 w-7 items-center justify-center rounded-lg bg-indigo-50 text-indigo-700" aria-hidden="true">
              <PanelIcon name={icon} />
            </span>
          )}
          {title}
        </h2>
        <Link href={href} className="text-sm text-slate-500 transition hover:text-indigo-600">
          {linkLabel} <span aria-hidden="true">&rarr;</span>
        </Link>
      </div>
      <div className="px-5 py-4">{children}</div>
    </section>
  );
}

/** A figure in the header. The label sits under the number but is read first. */
/**
 * One number at the top of the dashboard. The short colored bar above it gives
 * the row some color without boxing each number in a card: one segment for a
 * single color, or one per course for the course count.
 */
function Stat({ label, value, alert = false, accent = [] }) {
  return (
    <div className="flex flex-col-reverse gap-1">
      <dt className="text-xs text-[#a7e0c2]">{label}</dt>
      <dd
        className={`font-serif text-3xl leading-none ${alert ? "text-[#fca5a5]" : "text-white"}`}
      >
        {value}
      </dd>
      {accent.length > 0 && (
        <span className="mb-1.5 flex h-1 w-8 gap-0.5 overflow-hidden rounded-full" aria-hidden="true">
          {accent.map((color, i) => (
            <span key={i} className="h-full flex-1" style={{ backgroundColor: color }} />
          ))}
        </span>
      )}
    </div>
  );
}

function Tile({ href, kind, title, detail }) {
  return (
    <Link
      href={href}
      className="rounded-lg border border-slate-200 px-4 py-3 transition hover:border-slate-300 hover:bg-slate-50"
    >
      <p className="text-xs text-slate-500">{kind}</p>
      <p className="mt-0.5 truncate text-sm font-medium text-slate-900">{title}</p>
      <p className="truncate text-xs text-slate-500">{detail}</p>
    </Link>
  );
}

function Empty({ children }) {
  return <p className="text-sm text-slate-500">{children}</p>;
}

/** Minutes past midnight, with all-day items sorted to the top. */
function startMinutes(item) {
  if (item.isAllDay) return -1;
  return minutesOf(item.startTime) ?? -1;
}

/** The left-hand column of the timeline: "10 AM", or "All day". */
function startLabel(item) {
  if (item.isAllDay || !item.startTime) return "All day";
  return formatTime(item.startTime);
}

function greeting() {
  const hour = new Date().getHours();

  if (hour < 12) return "Good morning";
  if (hour < 18) return "Good afternoon";
  return "Good evening";
}

/** "Today, 11:59 PM", "Tomorrow", or "Thu" - relative reads faster than a date. */
function dueLabel(value, hasTime = true) {
  const due = new Date(value);

  const startOfDay = (d) => new Date(d.getFullYear(), d.getMonth(), d.getDate());
  const days = Math.round((startOfDay(due) - startOfDay(new Date())) / 86400000);

  // A date-only deadline has no time to show: ", 11:59 PM" would be invented.
  const time = hasTime === false
    ? ""
    : `, ${due.toLocaleTimeString(undefined, { hour: "numeric", minute: "2-digit" })}`;

  if (days === 0) return `due today${time}`;
  if (days === 1) return `due tomorrow${time}`;
  if (days < 0) return `was due ${due.toLocaleDateString(undefined, { month: "short", day: "numeric" })}`;

  return `due ${due.toLocaleDateString(undefined, { weekday: "short" })}${time}`;
}

/** The small icon beside each panel's title, so a section is found by shape. */
function PanelIcon({ name }) {
  const paths = {
    calendar: (
      <>
        <rect x="4" y="5" width="16" height="15" rx="2" />
        <path d="M8 3v4M16 3v4M4 10h16" />
      </>
    ),
    check: (
      <>
        <path d="M9 6h11M9 12h11M9 18h11" />
        <path d="m3.5 6 1.5 1.5L7.5 5M3.5 12l1.5 1.5L7.5 11M3.5 18l1.5 1.5L7.5 17" />
      </>
    ),
    cards: (
      <>
        <rect x="3" y="7" width="14" height="13" rx="2" />
        <path d="M7 4h12a2 2 0 0 1 2 2v11" />
      </>
    ),
    book: (
      <>
        <path d="M4 5a2 2 0 0 1 2-2h13v16H6a2 2 0 0 0-2 2z" />
        <path d="M4 21V5M8 7h7" />
      </>
    ),
  };

  return (
    <svg
      viewBox="0 0 24 24"
      className="h-4 w-4"
      fill="none"
      stroke="currentColor"
      strokeWidth="2"
      strokeLinecap="round"
      strokeLinejoin="round"
    >
      {paths[name]}
    </svg>
  );
}
