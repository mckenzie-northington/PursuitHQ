'use client';

// ---------------------------------------------------------------------------
// The one-time date-of-birth question, for accounts made before sign-up asked.
//
// Sits over the whole app until it is answered: an age rule only some
// accounts were ever checked against is not much of a rule. Like sign-up, it
// says nothing about where the line is, and it can be answered once - the API
// refuses to change a saved date, so it is no door to trying another year.
// ---------------------------------------------------------------------------

import { useState } from "react";
import { auth as authApi } from "@/lib/api";
import { useAuth } from "@/components/AuthProvider";
import { SUPPORT_EMAIL } from "@/lib/support";

export default function DateOfBirthPrompt() {
  const { user, updateUser, signOut } = useAuth();

  const [date, setDate] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [refused, setRefused] = useState("");

  if (!user?.needsDateOfBirth) return null;

  async function save(e) {
    e.preventDefault();
    setError("");
    setBusy(true);

    try {
      updateUser(await authApi.setDateOfBirth(date));
    } catch (err) {
      if (err.code === "AgeRequirement") {
        setRefused(err.message);
      } else {
        setError(err.message);
      }
      setBusy(false);
    }
  }

  return (
    <div
      role="dialog"
      aria-modal="true"
      aria-labelledby="dob-title"
      className="fixed inset-0 z-50 flex items-center justify-center bg-slate-900/60 px-6 py-6"
    >
      <div className="w-full max-w-sm rounded-xl border border-slate-200 bg-white p-6 shadow-xl">
        {refused ? (
          <div className="space-y-4 text-sm text-slate-600">
            <p className="text-slate-900">{refused}</p>
            <p>
              Email{" "}
              <a href={`mailto:${SUPPORT_EMAIL}`} className="font-medium text-indigo-600 hover:underline">
                {SUPPORT_EMAIL}
              </a>{" "}
              if you need to.
            </p>
            <button
              type="button"
              onClick={signOut}
              className="w-full rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white transition hover:bg-indigo-700"
            >
              Sign out
            </button>
          </div>
        ) : (
          <form onSubmit={save} className="space-y-4">
            <div>
              <h2 id="dob-title" className="font-serif text-2xl text-slate-900">
                One quick question
              </h2>
              <p className="mt-1 text-sm text-slate-600">
                We now ask everyone for their date of birth. You only need to answer once.
              </p>
            </div>

            {error && (
              <p role="alert" className="rounded-md border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700">{error}</p>
            )}

            <div>
              <label htmlFor="dob" className="block text-sm font-medium text-slate-700">
                Date of birth
              </label>
              <input
                id="dob"
                type="date"
                required
                value={date}
                onChange={(e) => setDate(e.target.value)}
                className="mt-1 w-full rounded-md border border-slate-300 px-3 py-2 text-sm outline-none focus:border-indigo-500 focus:ring-1 focus:ring-indigo-500"
              />
            </div>

            <button
              type="submit"
              disabled={busy || !date}
              className="w-full rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white transition hover:bg-indigo-700 disabled:opacity-50"
            >
              {busy ? "Saving..." : "Continue"}
            </button>

            <button
              type="button"
              onClick={signOut}
              className="w-full text-center text-sm text-slate-500 hover:text-slate-700"
            >
              Sign out instead
            </button>
          </form>
        )}
      </div>
    </div>
  );
}
