'use client';

import { useState } from "react";
import Link from "next/link";
import { auth } from "@/lib/api";
import { useAuth } from "@/components/AuthProvider";
import AuthShell from "@/components/AuthShell";
import { blockSignup, isOldEnough, isSignupBlocked } from "@/lib/age";
import { SUPPORT_EMAIL } from "@/lib/support";

// Deliberately says nothing about the age: naming the line tells somebody
// exactly which year to type next time. Same words as the API's refusal.
const REFUSAL = "Sorry, we can't create a PursuitHQ account for you.";

export default function RegisterPage() {
  const { signIn } = useAuth();
  const [form, setForm] = useState({
    firstName: "",
    lastName: "",
    email: "",
    password: "",
    major: "",
    graduationYear: "",
    dateOfBirth: "",
  });
  const [accepted, setAccepted] = useState(false);
  // "age" first, on its own; "details" only once the age step has passed;
  // "refused" once it has not.
  const [step, setStep] = useState("age");
  const [error, setError] = useState("");
  const [details, setDetails] = useState(null);
  const [busy, setBusy] = useState(false);

  function update(field, value) {
    setForm((prev) => ({ ...prev, [field]: value }));
  }

  function checkAge(e) {
    e.preventDefault();
    setError("");

    if (isSignupBlocked() || !isOldEnough(form.dateOfBirth)) {
      blockSignup();
      setStep("refused");
      return;
    }

    setStep("details");
  }

  async function handleSubmit(e) {
    e.preventDefault();
    setError("");
    setDetails(null);
    setBusy(true);

    try {
      const result = await auth.register({
        ...form,
        graduationYear: form.graduationYear ? Number(form.graduationYear) : null,
        major: form.major || null,
        timeZone: Intl.DateTimeFormat().resolvedOptions().timeZone || "America/New_York",
        acceptedTerms: accepted,
      });
      signIn(result.token, result.user);
    } catch (err) {
      // The API has the final say on age, whatever this page worked out.
      if (err.code === "AgeRequirement") {
        blockSignup();
        setStep("refused");
        setBusy(false);
        return;
      }

      setError(err.message);
      setDetails(err.details || null);
      setBusy(false);
    }
  }

  const input =
    "mt-1 w-full rounded-md border border-slate-300 px-3 py-2 text-sm outline-none focus:border-indigo-500 focus:ring-1 focus:ring-indigo-500";

  if (step === "refused") {
    return (
      <AuthShell title="Create your account" wide>
        <div className="space-y-4 text-sm text-slate-600">
          <p className="text-slate-900">{REFUSAL}</p>
          <p>
            If you think this is a mistake, email{" "}
            <a href={`mailto:${SUPPORT_EMAIL}`} className="font-medium text-indigo-600 hover:underline">
              {SUPPORT_EMAIL}
            </a>
            .
          </p>
          <Link href="/" className="inline-block font-medium text-indigo-600 hover:underline">
            Back to the home page
          </Link>
        </div>
      </AuthShell>
    );
  }

  if (step === "age") {
    return (
      <AuthShell title="Create your account" subtitle="Free for students. Takes about a minute." wide>
        {/* Its own step, before anything else is asked: nothing about
            somebody turned away here is ever sent anywhere. */}
        <form onSubmit={checkAge} className="space-y-4">
          <div>
            <label htmlFor="dateOfBirth" className="block text-sm font-medium text-slate-700">
              Date of birth
            </label>
            <input
              id="dateOfBirth"
              type="date"
              required
              value={form.dateOfBirth}
              onChange={(e) => update("dateOfBirth", e.target.value)}
              className={input}
            />
          </div>

          <button
            type="submit"
            className="w-full rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white transition hover:bg-indigo-700"
          >
            Continue
          </button>

          <p className="text-center text-sm text-slate-600">
            Already have an account?{" "}
            <Link href="/login" className="font-medium text-indigo-600 hover:underline">
              Sign in
            </Link>
          </p>
        </form>
      </AuthShell>
    );
  }

  return (
    <AuthShell title="Create your account" subtitle="Free for students. Takes about a minute." wide>
      <form onSubmit={handleSubmit} className="space-y-4">
        {error && (
          <div role="alert" className="rounded-md border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700">
            <p>{error}</p>
            {details && (
              <ul className="mt-1 list-inside list-disc">
                {Object.values(details).flat().map((d, i) => (
                  <li key={i}>{d}</li>
                ))}
              </ul>
            )}
          </div>
        )}

        <div className="grid grid-cols-2 gap-3">
          <div>
            <label className="block text-sm font-medium text-slate-700">First name</label>
            <input required value={form.firstName} onChange={(e) => update("firstName", e.target.value)} className={input} />
          </div>
          <div>
            <label className="block text-sm font-medium text-slate-700">Last name</label>
            <input required value={form.lastName} onChange={(e) => update("lastName", e.target.value)} className={input} />
          </div>
        </div>

        <div>
          <label className="block text-sm font-medium text-slate-700">Email</label>
          <input type="email" required value={form.email} onChange={(e) => update("email", e.target.value)} className={input} placeholder="you@school.edu" />
        </div>

        <div>
          <label className="block text-sm font-medium text-slate-700">Password</label>
          <input type="password" required value={form.password} onChange={(e) => update("password", e.target.value)} className={input} />
          <p className="mt-1 text-xs text-slate-500">
            At least 8 characters, with an uppercase letter, a lowercase letter, and a number.
          </p>
        </div>

        <div className="grid grid-cols-2 gap-3">
          <div>
            <label className="block text-sm font-medium text-slate-700">Major</label>
            <input value={form.major} onChange={(e) => update("major", e.target.value)} className={input} placeholder="Optional" />
          </div>
          <div>
            <label className="block text-sm font-medium text-slate-700">Grad year</label>
            <input type="number" value={form.graduationYear} onChange={(e) => update("graduationYear", e.target.value)} className={input} placeholder="2028" />
          </div>
        </div>

        {/* At the point the data is actually collected. A policy linked only
            from a footer somewhere is a policy nobody was shown. */}
        <label className="flex items-start gap-2 text-sm text-slate-600">
          <input
            type="checkbox"
            required
            checked={accepted}
            onChange={(e) => setAccepted(e.target.checked)}
            className="mt-0.5"
          />
          <span>
            I agree to the{" "}
            <Link href="/terms" target="_blank" className="font-medium text-indigo-600 hover:underline">
              terms of service
            </Link>{" "}
            and{" "}
            <Link href="/privacy" target="_blank" className="font-medium text-indigo-600 hover:underline">
              privacy policy
            </Link>
            .
          </span>
        </label>

        <button
          type="submit"
          disabled={busy || !accepted}
          className="w-full rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white transition hover:bg-indigo-700 disabled:opacity-50"
        >
          {busy ? "Creating account..." : "Create account"}
        </button>

        <p className="text-center text-sm text-slate-600">
          Already have an account?{" "}
          <Link href="/login" className="font-medium text-indigo-600 hover:underline">
            Sign in
          </Link>
        </p>
      </form>
    </AuthShell>
  );
}
