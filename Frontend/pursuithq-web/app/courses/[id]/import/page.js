'use client';

// ---------------------------------------------------------------------------
// Syllabus import: read a syllabus, review what was found, add the rows kept.
//
// Three steps, and the middle one is the point. The AI reads; the student
// decides. Nothing is saved until "Add to calendar", every row can be edited,
// unchecked or deleted, and rows with a missing or doubtful date say so
// rather than showing a date nobody wrote.
// ---------------------------------------------------------------------------

import { useEffect, useMemo, useState } from "react";
import Link from "next/link";
import { useParams } from "next/navigation";
import {
  courses as coursesApi,
  materials as materialsApi,
  syllabus as syllabusApi,
  isAiLimitError,
} from "@/lib/api";
import { useAuth } from "@/components/AuthProvider";
import AiNotice from "@/components/AiNotice";
import UsageBadge from "@/components/UsageBadge";

// What the API can read text from. Others stay out of the dropdown.
const READABLE = /\.(pdf|docx|txt|md)$/i;

const SOURCES = [
  { value: "file", label: "A file in this course" },
  { value: "upload", label: "Upload a file" },
  { value: "paste", label: "Paste text" },
];

// AssignmentType on the API.
const TYPES = [
  { value: 0, label: "Assignment" },
  { value: 1, label: "Exam" },
  { value: 2, label: "Quiz" },
  { value: 3, label: "Project" },
  { value: 4, label: "Reading" },
  { value: 5, label: "Other" },
];

// Why a row needs a look. YearFromCourse is fine - it is how the year was
// found - so it is shown quietly rather than as a warning.
const FLAG_TEXT = {
  NoDate: "The syllabus gives no date for this. Add one, or leave it out.",
  Ambiguous: "The date is unclear in the syllabus. Check it.",
  YearUnknown:
    "No year is given, and this course has no semester year or dates to work it out from. Add the date.",
  OutsideTerm: "This falls outside the course's start and end dates. Check it.",
  InvalidDate: "The date read from the syllabus does not exist. Check it.",
};

let nextKey = 1;

function toRow(item) {
  const flags = item.flags ?? [];
  const date = item.dueDate ?? "";
  const duplicate = item.duplicateOfTitle ?? null;

  return {
    key: nextKey++,
    // Off by default when it cannot be saved as it is, or would be added twice.
    include: Boolean(date) && !duplicate,
    title: item.title ?? "",
    type: item.type ?? 0,
    date,
    time: item.dueTime ? String(item.dueTime).slice(0, 5) : "",
    dateText: item.dateText ?? "",
    sourceText: item.sourceText ?? "",
    flags,
    duplicate,
  };
}

function blankRow() {
  return {
    key: nextKey++,
    include: true,
    title: "",
    type: 0,
    date: "",
    time: "",
    dateText: "",
    sourceText: "",
    flags: [],
    duplicate: null,
    added: true,
  };
}

export default function SyllabusImportPage() {
  const { id } = useParams();
  const courseId = Number(id);
  const { user, loading } = useAuth();

  const [course, setCourse] = useState(null);
  const [files, setFiles] = useState([]);
  const [ready, setReady] = useState(false);
  const [error, setError] = useState("");

  const [step, setStep] = useState("source"); // source | review | done
  const [mode, setMode] = useState("file");
  const [materialId, setMaterialId] = useState("");
  const [upload, setUpload] = useState(null);
  const [pasted, setPasted] = useState("");
  const [reading, setReading] = useState(false);

  const [rows, setRows] = useState([]);
  const [truncated, setTruncated] = useState(false);
  const [scheduleOnly, setScheduleOnly] = useState(false);
  const [lastSource, setLastSource] = useState(null);
  const [saving, setSaving] = useState(false);
  const [result, setResult] = useState(null);

  useEffect(() => {
    if (loading || !user) return;

    // State is set only in the callbacks, after the requests, and not at all
    // once the page has been left.
    let active = true;

    Promise.all([coursesApi.get(courseId), materialsApi.list(courseId)])
      .then(([courseData, list]) => {
        if (!active) return;

        setCourse(courseData);

        const readable = list.filter((f) => READABLE.test(f.fileName));
        setFiles(readable);

        // A file called "syllabus" is almost certainly the one; otherwise the
        // student picks, or uploads.
        const likely = readable.find((f) => /syllab/i.test(f.fileName));
        if (likely) setMaterialId(String(likely.id));
        if (readable.length === 0) setMode("upload");
      })
      .catch((err) => active && setError(err.message))
      .finally(() => active && setReady(true));

    return () => {
      active = false;
    };
  }, [loading, user, courseId]);

  async function read(e) {
    e.preventDefault();
    setReading(true);
    setError("");

    try {
      let source;

      if (mode === "paste") {
        source = { text: pasted };
      } else if (mode === "upload") {
        // Through the normal materials upload, with its checks and storage,
        // so the syllabus is also kept with the course's other files.
        const saved = await materialsApi.upload(courseId, upload, null, "Syllabus");
        setFiles((current) => [saved, ...current]);
        setMaterialId(String(saved.id));
        setMode("file");
        setUpload(null);
        source = { sourceMaterialId: saved.id };
      } else {
        source = { sourceMaterialId: Number(materialId) };
      }

      await extract(source);
    } catch (err) {
      // The upgrade window explains a refused credit; repeating it here
      // would just say it twice.
      if (!isAiLimitError(err)) setError(err.message);
    } finally {
      setReading(false);
    }
  }

  async function extract(source) {
    const preview = await syllabusApi.extract(courseId, source);

    setRows(preview.items.map(toRow));
    setTruncated(preview.truncated);
    setScheduleOnly(preview.scheduleOnly);
    setLastSource(source);
    setStep("review");
  }

  /** After a schedule-only read missed something: the same source, all of it. */
  async function readWholeSyllabus() {
    if (!lastSource) return;
    if (!confirm("Read the whole syllabus? This uses another syllabus import, and replaces the rows below.")) {
      return;
    }

    setReading(true);
    setError("");

    try {
      await extract({ ...lastSource, wholeDocument: true });
    } catch (err) {
      if (!isAiLimitError(err)) setError(err.message);
    } finally {
      setReading(false);
    }
  }

  function update(key, changes) {
    setRows((current) => current.map((r) => (r.key === key ? { ...r, ...changes } : r)));
  }

  function remove(key) {
    setRows((current) => current.filter((r) => r.key !== key));
  }

  const selected = useMemo(() => rows.filter((r) => r.include), [rows]);
  const missingDate = selected.filter((r) => !r.date);
  const missingTitle = selected.filter((r) => !r.title.trim());
  const canSave = selected.length > 0 && missingDate.length === 0 && missingTitle.length === 0 && !saving;

  async function save() {
    setSaving(true);
    setError("");

    try {
      const saved = await syllabusApi.confirm(
        courseId,
        selected.map((r) => ({
          title: r.title.trim(),
          type: Number(r.type),
          dueDate: r.date,
          dueTime: r.time ? `${r.time}:00` : null,
          description: r.sourceText ? `From the syllabus: ${r.sourceText}` : null,
        }))
      );

      setResult(saved);
      setStep("done");
    } catch (err) {
      setError(err.message);
    } finally {
      setSaving(false);
    }
  }

  function startOver() {
    setRows([]);
    setResult(null);
    setPasted("");
    setStep("source");
  }

  if (loading || !ready) {
    return <div role="status" className="mx-auto max-w-5xl px-6 py-10 text-slate-500">Loading…</div>;
  }

  const field =
    "w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm outline-none focus:border-indigo-500 focus:ring-1 focus:ring-indigo-500";

  const canRead =
    !reading
    && ((mode === "file" && materialId)
      || (mode === "upload" && upload)
      || (mode === "paste" && pasted.trim().length > 20));

  return (
    <div className="mx-auto max-w-5xl px-6 py-10">
      <div className="page-hero -mt-10 pb-8 pt-10">
      <Link href="/courses" className="text-sm text-indigo-600 hover:underline">
        &larr; Courses
      </Link>

      <h1 className="mt-2 font-serif text-3xl font-medium tracking-tight">Import a syllabus</h1>
      <p className="mt-1 text-sm text-slate-600">
        {course?.name}
        {course?.semester ? ` · ${course.semester}` : ""}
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

      {step === "source" && (
        <form onSubmit={read} className="mt-6 rounded-xl border border-slate-200 bg-white p-5">
          <h2 className="font-medium text-slate-900">Where is the syllabus?</h2>
          <p className="mt-1 text-sm text-slate-600">
            AI reads the deadlines and exam dates out of it. You check every one before anything
            is added.
          </p>

          <div className="mt-4 flex flex-wrap gap-1">
            {SOURCES.map((option) => (
              <button
                key={option.value}
                type="button"
                onClick={() => setMode(option.value)}
                aria-pressed={mode === option.value}
                className={`rounded-md px-3 py-1 text-sm font-medium transition-colors ${
                  mode === option.value ? "bg-indigo-600 text-white" : "text-slate-600 hover:bg-slate-100"
                }`}
              >
                {option.label}
              </button>
            ))}
          </div>

          <div className="mt-4">
            {mode === "file" &&
              (files.length === 0 ? (
                <p className="text-sm text-slate-600">
                  This course has no PDF, Word or text files yet. Upload the syllabus instead.
                </p>
              ) : (
                <select
                  value={materialId}
                  onChange={(e) => setMaterialId(e.target.value)}
                  className={`${field} max-w-md`}
                >
                  <option value="">Choose a file...</option>
                  {files.map((f) => (
                    <option key={f.id} value={f.id}>
                      {f.fileName}
                    </option>
                  ))}
                </select>
              ))}

            {mode === "upload" && (
              <div>
                <input
                  type="file"
                  accept=".pdf,.docx,.txt,.md"
                  onChange={(e) => setUpload(e.target.files?.[0] ?? null)}
                  className="block text-sm text-slate-700 file:mr-3 file:rounded-md file:border file:border-slate-300 file:bg-white file:px-3 file:py-1.5 file:text-sm file:text-slate-700 hover:file:bg-slate-50"
                />
                <p className="mt-2 text-xs text-slate-500">
                  PDF, Word or text. It is also saved to this course&apos;s materials.
                </p>
              </div>
            )}

            {mode === "paste" && (
              <textarea
                value={pasted}
                onChange={(e) => setPasted(e.target.value)}
                rows={10}
                maxLength={400000}
                placeholder="Paste the schedule or the whole syllabus..."
                className={field}
              />
            )}
          </div>

          <div className="mt-4 flex flex-wrap items-center gap-3">
            <button
              type="submit"
              disabled={!canRead}
              className="rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white transition-colors hover:bg-indigo-700 disabled:opacity-50"
            >
              {reading ? "Reading the syllabus..." : "Read syllabus"}
            </button>
            {!reading && <UsageBadge feature="SyllabusImport" />}
            {reading && (
              <span className="text-sm text-slate-500">
                A long syllabus is read in parts, so this can take a minute or two.
              </span>
            )}
          </div>

          <div className="mt-3">
            <AiNotice what="the dates" when="before" />
          </div>

          <p className="mt-4 border-t border-slate-100 pt-4 text-sm text-slate-600">
            Rather type them in?{" "}
            <Link href="/assignments" className="font-medium text-indigo-600 hover:underline">
              Add assignments by hand
            </Link>
            .
          </p>
        </form>
      )}

      {step === "review" && (
        <div className="mt-6 rounded-xl border border-slate-200 bg-white p-5">
          <div className="flex flex-wrap items-start justify-between gap-3">
            <div>
              <h2 className="font-medium text-slate-900">
                {rows.length === 0 ? "Nothing with a date was found" : "Check what was found"}
              </h2>
              <p className="mt-1 text-sm text-slate-600">
                Nothing is saved yet. Edit anything that is wrong, untick what you do not want, and
                add anything that was missed.
              </p>
            </div>
            <button
              onClick={startOver}
              className="rounded-md border border-slate-300 px-3 py-1.5 text-sm text-slate-700 hover:bg-slate-50"
            >
              Start over
            </button>
          </div>

          {scheduleOnly && (
            <div className="mt-4 flex flex-wrap items-center justify-between gap-3 rounded-md border border-slate-200 bg-slate-50 px-3 py-2 text-sm text-slate-700">
              <span>
                To keep it quick, only the parts of the syllabus with dates and deadlines were read.
              </span>
              <button
                onClick={readWholeSyllabus}
                disabled={reading}
                className="shrink-0 font-medium text-indigo-600 hover:underline disabled:opacity-50"
              >
                {reading ? "Reading the whole syllabus..." : "Missing something? Read the whole syllabus"}
              </button>
            </div>
          )}

          {truncated && (
            <p className="mt-4 rounded-md border border-amber-200 bg-amber-50 px-3 py-2 text-sm text-amber-800">
              This syllabus is very long, so the end was not read. Check the last weeks of term for
              anything missing, or paste just the schedule and read it again.
            </p>
          )}

          <ul className="mt-4 space-y-3">
            {rows.map((row) => (
              <li
                key={row.key}
                className={`rounded-lg border p-3 ${
                  row.include ? "border-slate-200" : "border-slate-200 bg-slate-50 opacity-75"
                }`}
              >
                <div className="flex flex-wrap items-start gap-3">
                  <input
                    type="checkbox"
                    checked={row.include}
                    onChange={(e) => update(row.key, { include: e.target.checked })}
                    aria-label={`Include ${row.title || "this item"}`}
                    className="mt-2 h-4 w-4 accent-indigo-600"
                  />

                  <div className="grid min-w-0 flex-1 gap-2 sm:grid-cols-[1fr_8rem_9.5rem_7rem]">
                    <input
                      value={row.title}
                      onChange={(e) => update(row.key, { title: e.target.value })}
                      maxLength={300}
                      placeholder="Title"
                      aria-label="Title"
                      className={field}
                    />
                    <select
                      value={row.type}
                      onChange={(e) => update(row.key, { type: Number(e.target.value) })}
                      aria-label="Type"
                      className={field}
                    >
                      {TYPES.map((t) => (
                        <option key={t.value} value={t.value}>
                          {t.label}
                        </option>
                      ))}
                    </select>
                    <input
                      type="date"
                      value={row.date}
                      onChange={(e) => update(row.key, { date: e.target.value })}
                      aria-label="Due date"
                      className={`${field} ${row.include && !row.date ? "border-amber-400" : ""}`}
                    />
                    <input
                      type="time"
                      value={row.time}
                      onChange={(e) => update(row.key, { time: e.target.value })}
                      aria-label="Due time (optional)"
                      title="Leave empty if the syllabus gives no time"
                      className={field}
                    />
                  </div>

                  <button
                    onClick={() => remove(row.key)}
                    className="mt-1 rounded p-1 text-slate-400 hover:bg-slate-100 hover:text-slate-700"
                    aria-label={`Delete ${row.title || "this item"}`}
                  >
                    ✕
                  </button>
                </div>

                <div className="ml-7 mt-2 space-y-1 text-xs">
                  {row.duplicate && (
                    <p className="text-amber-700">
                      Looks like &ldquo;{row.duplicate}&rdquo;, which is already in this course - left
                      unticked so it is not added twice.
                    </p>
                  )}
                  {row.flags
                    .filter((f) => FLAG_TEXT[f])
                    .map((f) => (
                      <p key={f} className="text-amber-700">
                        {FLAG_TEXT[f]}
                      </p>
                    ))}
                  {row.sourceText && (
                    <p className="text-slate-500">
                      <span className="font-medium">Syllabus:</span> {row.sourceText}
                      {row.flags.includes("YearFromCourse") && " (year from the course)"}
                    </p>
                  )}
                  {!row.time && row.date && (
                    <p className="text-slate-400">No time given - due by the end of that day.</p>
                  )}
                </div>
              </li>
            ))}
          </ul>

          <button
            onClick={() => setRows((current) => [...current, blankRow()])}
            className="mt-3 rounded-md border border-dashed border-slate-300 px-3 py-1.5 text-sm text-slate-700 hover:bg-slate-50"
          >
            + Add a row
          </button>

          <div className="mt-5 flex flex-wrap items-center gap-3 border-t border-slate-100 pt-4">
            <button
              onClick={save}
              disabled={!canSave}
              className="rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white transition-colors hover:bg-indigo-700 disabled:opacity-50"
            >
              {saving
                ? "Adding..."
                : `Add ${selected.length} ${selected.length === 1 ? "item" : "items"} to the calendar`}
            </button>
            {missingDate.length > 0 && (
              <span className="text-sm text-amber-700">
                {missingDate.length} ticked {missingDate.length === 1 ? "item needs" : "items need"} a
                date.
              </span>
            )}
            {missingTitle.length > 0 && (
              <span className="text-sm text-amber-700">Every ticked item needs a title.</span>
            )}
          </div>
        </div>
      )}

      {step === "done" && result && (
        <div className="mt-6 rounded-xl border border-slate-200 bg-white p-5">
          <h2 className="font-medium text-slate-900">
            Added {result.created} {result.created === 1 ? "item" : "items"}
          </h2>
          <p className="mt-1 text-sm text-slate-600">
            They are on your calendar and in your assignments, with reminders like anything you
            add by hand.
          </p>

          {result.likelyDuplicates?.length > 0 && (
            <p className="mt-3 rounded-md border border-amber-200 bg-amber-50 px-3 py-2 text-sm text-amber-800">
              You kept {result.likelyDuplicates.length === 1 ? "one item" : `${result.likelyDuplicates.length} items`}{" "}
              that looked like something already there ({result.likelyDuplicates.join(", ")}). If
              that was a mistake, delete the extra from your assignments.
            </p>
          )}

          <div className="mt-4 flex flex-wrap gap-2">
            <Link
              href="/calendar"
              className="rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white transition-colors hover:bg-indigo-700"
            >
              Open the calendar
            </Link>
            <Link
              href="/assignments"
              className="rounded-md border border-slate-300 px-4 py-2 text-sm font-medium text-slate-700 hover:bg-slate-50"
            >
              See assignments
            </Link>
            <button
              onClick={startOver}
              className="rounded-md border border-slate-300 px-4 py-2 text-sm font-medium text-slate-700 hover:bg-slate-50"
            >
              Import another
            </button>
          </div>
        </div>
      )}
    </div>
  );
}
