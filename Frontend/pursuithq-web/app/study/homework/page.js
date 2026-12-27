'use client';

import { useEffect, useRef, useState } from "react";
import Link from "next/link";
import { courses as coursesApi, homework as homeworkApi, isAiLimitError } from "@/lib/api";
import { preparePhoto } from "@/lib/photo";
import { useAuth } from "@/components/AuthProvider";
import AiNotice from "@/components/AiNotice";
import Markdown from "@/components/Markdown";
import RichText from "@/components/RichText";
import UsageBadge from "@/components/UsageBadge";

const primary =
  "rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white transition hover:bg-indigo-700 disabled:opacity-50";
const secondary =
  "rounded-md border border-slate-300 px-4 py-2 text-sm font-medium text-slate-700 transition hover:bg-slate-50 disabled:opacity-50";
const field =
  "mt-1 w-full rounded-md border border-slate-300 px-3 py-2 text-sm outline-none focus:border-indigo-500 focus:ring-1 focus:ring-indigo-500";

/** Keeps the open problem in the address, so a refresh or the back button finds it. */
function rememberInUrl(id) {
  window.history.replaceState(null, "", id ? `/study/homework?problem=${id}` : "/study/homework");
}

export default function HomeworkPage() {
  const { user, loading } = useAuth();

  const [courseList, setCourseList] = useState([]);
  const [history, setHistory] = useState([]);
  const [problem, setProblem] = useState(null);
  const [ready, setReady] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => {
    if (loading || !user) return;
    let active = true;

    (async () => {
      try {
        const [courseData, problems] = await Promise.all([coursesApi.list(), homeworkApi.list()]);
        if (!active) return;
        setCourseList(courseData);
        setHistory(problems);

        const wanted = Number(new URLSearchParams(window.location.search).get("problem"));
        if (wanted) {
          const found = await homeworkApi.get(wanted);
          if (active) setProblem(found);
        }
      } catch (err) {
        if (active) setError(err.message);
      } finally {
        if (active) setReady(true);
      }
    })();

    return () => {
      active = false;
    };
  }, [loading, user]);

  function show(next) {
    setError("");
    setProblem(next);
    rememberInUrl(next?.id);
    window.scrollTo({ top: 0 });
  }

  async function open(id) {
    try {
      show(await homeworkApi.get(id));
    } catch (err) {
      setError(err.message);
    }
  }

  async function remove(item) {
    if (!confirm("Delete this problem, with its hints and solution?")) return;

    try {
      await homeworkApi.remove(item.id);
      setHistory((list) => list.filter((p) => p.id !== item.id));
      if (problem?.id === item.id) show(null);
    } catch (err) {
      setError(err.message);
    }
  }

  if (loading || !ready) {
    return <div role="status" className="mx-auto max-w-4xl px-6 py-10 text-slate-500">Loading…</div>;
  }

  return (
    <div className="mx-auto max-w-4xl px-6 py-10">
      <div className="page-hero -mt-10 pb-8 pt-10">
        <Link href="/study" className="text-sm text-indigo-600 hover:underline">
          &larr; Study
        </Link>
        <h1 className="mt-2 font-serif text-3xl font-medium tracking-tight">Homework help</h1>
        <p className="mt-1 text-sm text-slate-600">
          Get a hint, another hint, or the full solution. Your call.
        </p>
      </div>

      {error && (
        <div role="alert" className="mt-4 flex items-start justify-between gap-3 rounded-md border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700">
          <span>{error}</span>
          <button onClick={() => setError("")} className="shrink-0 font-medium">
            Dismiss
          </button>
        </div>
      )}

      {problem ? (
        <Problem
          key={problem.id}
          problem={problem}
          onChange={setProblem}
          onNew={() => show(null)}
        />
      ) : (
        <AskForm
          courseList={courseList}
          onSolved={(solved) => {
            setHistory((list) => [solved, ...list]);
            show(solved);
          }}
        />
      )}

      <h2 className="mt-10 font-medium text-slate-900">Your problems</h2>

      {history.length === 0 ? (
        <p className="mt-2 text-sm text-slate-500">
          Problems you ask about are kept here, so you can come back to them before a test.
        </p>
      ) : (
        <ul className="mt-3 divide-y divide-slate-200 rounded-xl border border-slate-200 bg-white">
          {history.map((item) => (
            <li key={item.id} className="flex items-center justify-between gap-4 px-4 py-3">
              <button
                onClick={() => open(item.id)}
                aria-current={problem?.id === item.id ? "true" : undefined}
                className="min-w-0 flex-1 text-left"
              >
                <span className="line-clamp-2 break-words text-sm font-medium text-slate-900">
                  <RichText text={preview(item.problemText)} />
                </span>
                <span className="mt-0.5 block truncate text-xs text-slate-500">
                  {item.courseName && `${item.courseName} · `}
                  {new Date(item.createdAt).toLocaleDateString()}
                </span>
              </button>
              <button
                onClick={() => remove(item)}
                aria-label={`Delete problem: ${item.problemText.slice(0, 60)}`}
                className="shrink-0 text-sm text-slate-400 transition hover:text-red-600"
              >
                Delete
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

/** One line of the problem, without the markdown a list has no room for. */
function preview(text) {
  return text.slice(0, 160).replace(/\$\$/g, "$").replace(/[#*`]/g, "").replace(/\s+/g, " ").trim();
}

// ---------- asking ----------

function AskForm({ courseList, onSolved }) {
  const [text, setText] = useState("");
  const [courseId, setCourseId] = useState("");
  const [photo, setPhoto] = useState(null);
  const [photoUrl, setPhotoUrl] = useState(null);
  const [busy, setBusy] = useState(null);
  const [error, setError] = useState("");
  const picker = useRef(null);

  // The preview is a temporary address the browser holds until told not to.
  useEffect(() => () => {
    if (photoUrl) URL.revokeObjectURL(photoUrl);
  }, [photoUrl]);

  async function choosePhoto(file) {
    if (!file) return;
    setError("");

    try {
      const ready = await preparePhoto(file);
      setPhoto(ready);
      setPhotoUrl(URL.createObjectURL(ready));
    } catch (err) {
      setError(err.message);
    }
  }

  function removePhoto() {
    setPhoto(null);
    setPhotoUrl(null);
    picker.current?.focus();
  }

  function onPaste(e) {
    const file = [...e.clipboardData.files].find((f) => f.type.startsWith("image/"));
    if (!file) return;
    e.preventDefault();
    choosePhoto(file);
  }

  async function submit(e) {
    e.preventDefault();
    if (busy) return;

    if (!text.trim() && !photo) {
      setError("Type the problem or add a photo of it.");
      return;
    }

    // Which of the two buttons was pressed. Enter in the form means a hint.
    const showSolution = e.nativeEvent.submitter?.value === "solution";
    setBusy(showSolution ? "solution" : "hint");
    setError("");

    try {
      onSolved(await homeworkApi.solve({ text: text.trim(), photo, courseId, showSolution }));
    } catch (err) {
      // Out of credits is already explained by the upgrade window.
      if (!isAiLimitError(err)) setError(err.message);
      setBusy(null);
    }
  }

  return (
    <form onSubmit={submit} onPaste={onPaste} className="mt-6 rounded-xl border border-slate-200 bg-white p-5">
      <label htmlFor="problem" className="block text-sm font-medium text-slate-700">
        {photo ? "Which problem, or where are you stuck? (optional)" : "Your problem"}
      </label>
      <textarea
        id="problem"
        rows={photo ? 2 : 5}
        maxLength={4000}
        value={text}
        onChange={(e) => setText(e.target.value)}
        disabled={Boolean(busy)}
        placeholder={photo ? "Number 4, part b" : "Type it, or paste a screenshot here"}
        className={field}
      />

      {photoUrl ? (
        <div className="mt-3 flex items-start gap-3">
          {/* A local preview: next/image has nothing to optimise here. */}
          {/* eslint-disable-next-line @next/next/no-img-element */}
          <img
            src={photoUrl}
            alt="The problem you are sending"
            className="max-h-64 min-w-0 rounded-md border border-slate-200 object-contain"
          />
          <button type="button" onClick={removePhoto} disabled={Boolean(busy)} className={`shrink-0 ${secondary}`}>
            Remove
          </button>
        </div>
      ) : (
        <button
          type="button"
          ref={picker}
          onClick={() => document.getElementById("problem-photo").click()}
          disabled={Boolean(busy)}
          className={`mt-3 ${secondary}`}
        >
          Add a photo
        </button>
      )}
      {/* On a phone, accept="image/*" offers the camera as well as the library. */}
      <input
        id="problem-photo"
        type="file"
        accept="image/*"
        hidden
        onChange={(e) => {
          choosePhoto(e.target.files[0]);
          e.target.value = "";
        }}
      />

      {courseList.length > 0 && (
        <div className="mt-4 sm:max-w-xs">
          <label htmlFor="problem-course" className="block text-sm font-medium text-slate-700">
            Course (optional)
          </label>
          <select
            id="problem-course"
            value={courseId}
            onChange={(e) => setCourseId(e.target.value)}
            disabled={Boolean(busy)}
            className={field}
          >
            <option value="">No course</option>
            {courseList.map((c) => (
              <option key={c.id} value={c.id}>
                {c.name}
              </option>
            ))}
          </select>
        </div>
      )}

      {error && (
        <p role="alert" className="mt-4 rounded-md border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700">
          {error}
        </p>
      )}

      <div className="mt-5 flex flex-wrap items-center gap-2">
        <button type="submit" value="hint" disabled={Boolean(busy)} className={primary}>
          {busy === "hint" ? "Working it out..." : "Give me a hint"}
        </button>
        <button type="submit" value="solution" disabled={Boolean(busy)} className={secondary}>
          {busy === "solution" ? "Working it out..." : "Full solution"}
        </button>
        <UsageBadge feature="HomeworkHelp" />
      </div>

      <p role="status" className="mt-2 text-xs text-slate-500">
        {busy
          ? "Solving it and checking the answer. This can take up to a minute."
          : "One credit covers the problem: every hint and the solution."}
      </p>

      <div className="mt-3">
        <AiNotice what="the hints and solution" when="before" />
      </div>
    </form>
  );
}

// ---------- one problem ----------

function Problem({ problem, onChange, onNew }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  async function reveal(call) {
    setBusy(true);
    setError("");

    try {
      onChange(await call(problem.id));
    } catch (err) {
      setError(err.message);
    } finally {
      setBusy(false);
    }
  }

  const { hints, hintsLeft, solution } = problem;

  return (
    <div className="mt-6 space-y-4">
      <section className="rounded-xl border border-slate-200 bg-white p-5">
        <div className="flex items-start justify-between gap-3">
          <h2 className="text-xs font-medium uppercase tracking-wide text-slate-500">
            The problem{problem.courseName && ` · ${problem.courseName}`}
          </h2>
          <button onClick={onNew} className="shrink-0 text-sm font-medium text-indigo-600 hover:underline">
            New problem
          </button>
        </div>
        <div className="mt-2 break-words">
          <Markdown text={problem.problemText} />
        </div>
        <p className="mt-3 text-xs text-slate-500">
          Read something wrong? Start a new problem and type it out.
        </p>
      </section>

      <div aria-live="polite" className="space-y-4">
        {hints.map((hint, i) => (
          <section key={i} className="rounded-xl border border-indigo-200 bg-indigo-50 p-5">
            <h2 className="text-sm font-semibold text-indigo-700">Hint {i + 1}</h2>
            <div className="mt-1 break-words">
              <Markdown text={hint} />
            </div>
          </section>
        ))}

        {solution && (
          <section className="rounded-xl border border-slate-200 bg-white p-5">
            <h2 className="font-medium text-slate-900">Full solution</h2>
            <div className="mt-3 break-words">
              <Markdown text={solution} />
            </div>
          </section>
        )}
      </div>

      {error && (
        <p role="alert" className="text-sm text-red-700">
          {error}
        </p>
      )}

      {!solution && (
        <div className="flex flex-wrap items-center gap-2">
          {hintsLeft > 0 && (
            <button onClick={() => reveal(homeworkApi.hint)} disabled={busy} className={primary}>
              {hints.length === 0 ? "Give me a hint" : "Another hint"}
            </button>
          )}
          <button
            onClick={() => reveal(homeworkApi.solution)}
            disabled={busy}
            className={hintsLeft > 0 ? secondary : primary}
          >
            Full solution
          </button>
          <span className="text-xs text-slate-500">
            {hintsLeft > 0
              ? `${hintsLeft} more ${hintsLeft === 1 ? "hint" : "hints"}`
              : "That was the last hint."}
          </span>
        </div>
      )}

      <AiNotice what={solution ? "this solution" : "these hints"} />
    </div>
  );
}
