'use client';

// A group invite link. Public: it is often opened by somebody with no
// account yet, so the page shows what they are being asked to join and then
// sends them to sign up or sign in - and back here afterwards.

import { useEffect, useState } from "react";
import Link from "next/link";
import { useParams, useRouter } from "next/navigation";
import { invites } from "@/lib/api";
import { useAuth } from "@/components/AuthProvider";
import { rememberReturnTo } from "@/lib/returnTo";
import AuthShell from "@/components/AuthShell";

export default function InvitePage() {
  const { token } = useParams();
  const { user, loading } = useAuth();
  const router = useRouter();

  const [preview, setPreview] = useState(null);
  const [error, setError] = useState("");
  const [joining, setJoining] = useState(false);

  // Waits for the session check, so a signed-in visitor's preview can say
  // whether they are already in the group.
  useEffect(() => {
    if (loading) return;
    let active = true;

    invites
      .preview(token)
      .then((result) => active && setPreview(result))
      .catch((err) => active && setError(describe(err)));

    return () => {
      active = false;
    };
  }, [token, loading, user]);

  function goSignIn(path) {
    rememberReturnTo(`/invite/${token}`);
    router.push(path);
  }

  async function join() {
    setJoining(true);
    setError("");

    try {
      const result = await invites.join(token);
      router.push(`/messages?c=${result.conversationId}`);
    } catch (err) {
      setError(describe(err));
      setJoining(false);
    }
  }

  const button =
    "w-full rounded-md bg-indigo-600 px-4 py-2 text-sm font-medium text-white transition-colors hover:bg-indigo-700 disabled:opacity-50";
  const secondary =
    "w-full rounded-md border border-slate-300 px-4 py-2 text-sm font-medium text-slate-700 transition-colors hover:bg-slate-50";

  return (
    <AuthShell
      title={preview ? `Join “${preview.groupName}”` : "Group invite"}
      subtitle={
        preview
          ? `${preview.memberCount} ${preview.memberCount === 1 ? "person" : "people"} in this group chat on PursuitHQ.`
          : "You've been invited to a group chat on PursuitHQ."
      }
    >
      {error && (
        <div role="alert" className="mb-4 rounded-md border border-red-200 bg-red-50 px-3 py-2 text-sm text-red-700">
          {error}
        </div>
      )}

      {!preview && !error && <p className="text-sm text-slate-500">Checking the link…</p>}

      {preview && (
        <div className="space-y-4">
          {preview.description && (
            <p className="rounded-md bg-slate-50 px-3 py-2 text-sm text-slate-700">
              {preview.description}
            </p>
          )}

          {preview.conversationId ? (
            <>
              <p className="text-sm text-slate-600">You&apos;re already in this group.</p>
              <Link href={`/messages?c=${preview.conversationId}`} className={`block text-center ${button}`}>
                Open the chat
              </Link>
            </>
          ) : user ? (
            <>
              <button onClick={join} disabled={joining} className={button}>
                {joining ? "Joining…" : "Join the group"}
              </button>
              <p className="text-xs text-slate-500">
                Everyone in the group will see your name and profile picture, and you&apos;ll see
                their messages from now on. You can leave at any time.
              </p>
            </>
          ) : (
            <>
              <button onClick={() => goSignIn("/register")} className={button}>
                Create a free account to join
              </button>
              <button onClick={() => goSignIn("/login")} className={secondary}>
                I already have an account
              </button>
              <p className="text-xs text-slate-500">
                You&apos;ll come back to this page after signing in.
              </p>
            </>
          )}

          <p className="text-xs text-slate-400">
            This link works until{" "}
            {new Date(preview.expiresAtUtc).toLocaleDateString(undefined, {
              month: "long",
              day: "numeric",
              year: "numeric",
            })}
            .
          </p>
        </div>
      )}
    </AuthShell>
  );
}

function describe(err) {
  if (err.status === 429) return "Too many tries from this network. Wait a few minutes and try again.";
  return err.message;
}
