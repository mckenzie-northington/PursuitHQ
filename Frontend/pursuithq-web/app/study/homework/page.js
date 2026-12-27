'use client';

import { useEffect, useRef, useState } from "react";
import Link from "next/link";
import { courses as coursesApi, homework as homeworkApi, isAiLimitError } from "@/lib/api";
import { preparePhoto } from "@/lib/photo";
import { usePhoneLink } from "@/lib/usePhoneLink";
import { useAuth } from "@/components/AuthProvider";
import AiNotice from "@/components/AiNotice";
import FileButton from "@/components/FileButton";
import Markdown from "@/components/Markdown";
import PhonePhotoDialog from "@/components/PhonePhotoDialog";
import RichText from "@/components/RichText";
import UsageBadge from "@/components/UsageBadge";

const MAX_PDF_BYTES = 10 * 1024 * 1024;

const primary =
  "rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white transition hover:bg-indigo-700 disabled:opacity-50";
const secondary =
  "rounded-md border border-slate-300 px-4 py-2 text-sm font-medium text-slate-700 transition hover:bg-slate-50 disabled:opacity-50";
const field =
  "mt-1 w-full rounded-md border border-slate-300 px-3 py-2 text-sm outline-none focus:border-indigo-500 focus:ring-1 focus:ring-indigo-500";

const EMPTY_DRAFT = { text: "", file: null, photoUrl: null };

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

  // The form's contents live here, because a photo can arrive from the phone
  // while a solved problem is on screen. The course carries over: the next
  // problem is usually from the same homework.
  const [draft, setDraft] = useState(EMPTY_DRAFT);
  const [courseId, setCourseId] = useState("");
  // "hint" or "solution" while one is being worked out.
  const [solving, setSolving] = useState(null);

  // Photos that arrived while another problem was still in hand.
  const [queue, setQueue] = useState([]);
  const [showingCode, setShowingCode] = useState(false);

  const phone = usePhoneLink((photo) => {
    setShowingCode(false);
    if (solving || queue.length > 0 || (!problem && draft.file)) setQueue((list) => [...list, photo]);
    else startWith(photo);
  });

  // The preview is a temporary address the browser holds until told not to.
  const { photoUrl } = draft;
  useEffect(() => () => {
    if (photoUrl) URL.revokeObjectURL(photoUrl);
  }, [photoUrl]);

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

  /** Opens the form with this file in it, keeping anything already typed. */
  function startWith(file) {
    // The form is in use, even if an older problem is on screen.
    if (solving) {
      setQueue((list) => [...list, file]);
      return;
    }

    if (problem) show(null);
    setError("");
    setDraft((d) => ({
      ...d,
      file,
      photoUrl: file.type === "application/pdf" ? null : URL.createObjectURL(file),
    }));
  }

  function startNext() {
    startWith(queue[0]);
    setQueue((list) => list.slice(1));
  }

  async function chooseFile(chosen) {
    setError("");

    if (chosen.type === "application/pdf") {
      if (chosen.size > MAX_PDF_BYTES) {
        setError("That PDF is over 10MB. Try a smaller one, or a photo of just the problem.");
      } else {
        startWith(chosen);
      }
      return;
    }

    try {
      startWith(await preparePhoto(chosen));
    } catch (err) {
      setError(err.message);
    }
  }

  function openPhone() {
    setShowingCode(true);
    if (!phone.started) phone.connect();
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

      {(phone.connected || queue.length > 0) && (
        <PhoneBar
          connected={phone.connected}
          waiting={queue.length}
          busy={Boolean(solving)}
          onNext={startNext}
          onDisconnect={phone.disconnect}
          error={phone.error}
        />
      )}

      {problem ? (
        <Problem
          key={problem.id}
          problem={problem}
          onChange={setProblem}
          onNew={() => (queue.length > 0 && !solving ? startNext() : show(null))}
          onPhoto={chooseFile}
        />
      ) : (
        <AskForm
          courseList={courseList}
          courseId={courseId}
          onCourse={setCourseId}
          draft={draft}
          onDraft={setDraft}
          busy={solving}
          onBusy={setSolving}
          onFile={chooseFile}
          onUsePhone={phone.connected ? null : openPhone}
          onSolved={(solved) => {
            setDraft(EMPTY_DRAFT);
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

      {showingCode && <PhonePhotoDialog phone={phone} onClose={() => setShowingCode(false)} />}
    </div>
  );
}

/** Says the phone is connected, and holds the photos that are waiting. */
function PhoneBar({ connected, waiting, busy, onNext, onDisconnect, error }) {
  return (
    <div className="mt-4 rounded-xl border border-slate-200 bg-white px-4 py-3">
      <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-2">
        <p role="status" className="text-sm text-slate-600">
          {waiting > 0
            ? `${waiting} more ${waiting === 1 ? "photo" : "photos"} from your phone`
            : "Phone connected. Photograph the next problem and it opens here."}
        </p>
        <div className="flex items-center gap-3">
          {waiting > 0 && (
            <button type="button" onClick={onNext} disabled={busy} className={secondary}>
              Next photo
            </button>
          )}
          {connected && (
            <button type="button" onClick={onDisconnect} className="text-sm text-slate-500 hover:underline">
              Disconnect
            </button>
          )}
        </div>
      </div>
      {error && <p role="alert" className="mt-2 text-sm text-red-700">{error}</p>}
    </div>
  );
}

/** One line of the problem, without the markdown a list has no room for. */
function preview(text) {
  return text.slice(0, 160).replace(/\$\$/g, "$").replace(/[#*`]/g, "").replace(/\s+/g, " ").trim();
}

// ---------- asking ----------

function AskForm({ courseList, courseId, onCourse, draft, onDraft, busy, onBusy, onFile, onUsePhone, onSolved }) {
  const { text, file, photoUrl } = draft;
  const [error, setError] = useState("");
  const textarea = useRef(null);

  function removeFile() {
    onDraft((d) => ({ ...d, file: null, photoUrl: null }));
    textarea.current?.focus();
  }

  function onPaste(e) {
    const pasted = [...e.clipboardData.files].find((f) => f.type.startsWith("image/"));
    if (!pasted) return;
    e.preventDefault();
    onFile(pasted);
  }

  async function submit(e) {
    e.preventDefault();
    if (busy) return;

    if (!text.trim() && !file) {
      setError("Type the problem, or add a photo or PDF of it.");
      return;
    }

    // Which of the two buttons was pressed. Enter in the form means a hint.
    const showSolution = e.nativeEvent.submitter?.value === "solution";
    onBusy(showSolution ? "solution" : "hint");
    setError("");

    try {
      onSolved(await homeworkApi.solve({ text: text.trim(), file, courseId, showSolution }));
    } catch (err) {
      // Out of credits is already explained by the upgrade window.
      if (!isAiLimitError(err)) setError(err.message);
    } finally {
      onBusy(null);
    }
  }

  return (
    <form onSubmit={submit} onPaste={onPaste} className="mt-6 rounded-xl border border-slate-200 bg-white p-5">
      <label htmlFor="problem" className="block text-sm font-medium text-slate-700">
        {file ? "Which problem, or where are you stuck? (optional)" : "Your problem"}
      </label>
      <textarea
        id="problem"
        ref={textarea}
        rows={file ? 2 : 5}
        maxLength={4000}
        value={text}
        onChange={(e) => onDraft((d) => ({ ...d, text: e.target.value }))}
        disabled={Boolean(busy)}
        placeholder={file ? "Number 4, part b" : "Type it, or paste a screenshot here"}
        className={field}
      />

      {file ? (
        <div className="mt-3 flex items-start gap-3">
          {photoUrl ? (
            <>
          {/* A local preview: next/image has nothing to optimise here. */}
          {/* eslint-disable-next-line @next/next/no-img-element */}
          <img
            src={photoUrl}
            alt="The problem you are sending"
            className="max-h-64 min-w-0 rounded-md border border-slate-200 object-contain"
          />
            </>
          ) : (
            <p className="min-w-0 flex-1 truncate rounded-md border border-slate-200 bg-slate-50 px-3 py-2 text-sm text-slate-700">
              {file.name}
            </p>
          )}
          <button type="button" onClick={removeFile} disabled={Boolean(busy)} className={`shrink-0 ${secondary}`}>
            Remove
          </button>
        </div>
      ) : (
        <div className="mt-3 flex flex-wrap gap-2">
          {/* Which one shows depends on the device: a touch screen has a camera
              worth using, and a computer borrows the phone's. */}
          <FileButton
            accept="image/*"
            capture
            onFile={onFile}
            disabled={Boolean(busy)}
            className={`hidden pointer-coarse:block ${secondary}`}
          >
            Take a photo
          </FileButton>
          {onUsePhone && (
            <button
              type="button"
              onClick={onUsePhone}
              disabled={Boolean(busy)}
              className={`pointer-coarse:hidden ${secondary}`}
            >
              Use your phone
            </button>
          )}
          <FileButton
            accept="image/*,application/pdf"
            onFile={onFile}
            disabled={Boolean(busy)}
            className={secondary}
          >
            Upload a photo or PDF
          </FileButton>
        </div>
      )}

      {courseList.length > 0 && (
        <div className="mt-4 sm:max-w-xs">
          <label htmlFor="problem-course" className="block text-sm font-medium text-slate-700">
            Course (optional)
          </label>
          <select
            id="problem-course"
            value={courseId}
            onChange={(e) => onCourse(e.target.value)}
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

function Problem({ problem, onChange, onNew, onPhoto }) {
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

      <div className="flex flex-wrap gap-2 border-t border-slate-200 pt-4">
        <FileButton accept="image/*" capture onFile={onPhoto} className={`hidden pointer-coarse:block ${primary}`}>
          Photograph the next problem
        </FileButton>
        <button type="button" onClick={onNew} className={secondary}>
          New problem
        </button>
      </div>

      <AiNotice what={solution ? "this solution" : "these hints"} />
    </div>
  );
}
