'use client';

// ---------------------------------------------------------------------------
// Holds the signed-in student in React state so any page can read it, and
// redirects to /login when there is no valid session.
// ---------------------------------------------------------------------------

import { createContext, useContext, useEffect, useState } from "react";
import { useRouter, usePathname } from "next/navigation";
import { auth, getStoredUser, getToken, setSession, clearSession } from "@/lib/api";
import { setStoredUser } from "@/lib/api";
import { resetUsage } from "@/lib/useUsage";

const AuthContext = createContext(null);

/**
 * Pages that render without a session.
 *
 * The two policy pages belong here for a reason beyond convenience: they are
 * linked from the sign-up form, and somebody deciding whether to hand over
 * their coursework and messages is exactly the person who needs to read them -
 * before they have an account. Bouncing them to /login would mean the only
 * people who can read the privacy policy are the ones who already agreed to it.
 */
const PUBLIC_ROUTES = [
  // The landing page. Somebody deciding whether to sign up has to be able to
  // see what this is first - bouncing them to /login means the only people who
  // can find out what PursuitHQ does are the ones who already joined.
  "/",
  "/login",
  "/register",
  "/forgot-password",
  "/reset-password",
  "/privacy",
  "/terms",
  // Reached from a link in an email footer, by somebody who may well not be
  // signed in on the device they opened the email on. Bouncing an unsubscribe
  // link to /login is exactly the behaviour mail providers treat as not having
  // an opt-out at all.
  "/unsubscribe",
  // The link in the welcome email. Often opened on a phone that is not
  // signed in, and verifying needs nothing but the link itself.
  "/verify-email",
  // What Student Pro costs. Somebody deciding whether to sign up should be
  // able to see the price first.
  "/pricing",
  // Read before buying, and by people who can no longer sign in to ask for
  // a refund.
  "/refunds",
  // Opened on a phone from the QR code in Homework help. The code in the
  // address is the permission, so nobody signs in on the phone.
  "/phone",
];

/**
 * Pages under these are public too. A group invite link is opened by people
 * who often have no account yet; the page itself sends them to sign up.
 */
const PUBLIC_PREFIXES = ["/invite/"];

function isPublic(pathname) {
  return PUBLIC_ROUTES.includes(pathname) || PUBLIC_PREFIXES.some((p) => pathname.startsWith(p));
}

/**
 * Where to go after signing in, when somebody arrived through an invite link.
 *
 * Kept in sessionStorage rather than a ?next= parameter, so it survives going
 * from sign-in to sign-up and back without every link carrying it - and only
 * an /invite/ path is honoured, so it can never send anybody off-site.
 */
const RETURN_KEY = "pursuithq.returnTo";

export function rememberReturnTo(path) {
  try {
    sessionStorage.setItem(RETURN_KEY, path);
  } catch {
    // Storage can be off (private mode); they land on the dashboard instead.
  }
}

function takeReturnTo() {
  try {
    const path = sessionStorage.getItem(RETURN_KEY);
    sessionStorage.removeItem(RETURN_KEY);
    return path && /^\/invite\/[A-Za-z0-9_-]{1,64}$/.test(path) ? path : null;
  } catch {
    return null;
  }
}

export function AuthProvider({ children }) {
  const [user, setUser] = useState(null);
  const [loading, setLoading] = useState(true);
  const router = useRouter();
  const pathname = usePathname();

  useEffect(() => {
    const token = getToken();

    if (!token) {
      setUser(null);
      setLoading(false);
      if (!isPublic(pathname)) router.replace("/login");
      return;
    }

    // Show the stored user immediately, then confirm with the API that the
    // token is still valid (it expires after 60 minutes).
    setUser(getStoredUser());

    auth
      .me()
      .then((profile) => {
        setUser(profile);
        setLoading(false);
      })
      .catch(() => {
        clearSession();
        setUser(null);
        setLoading(false);
        if (!isPublic(pathname)) router.replace("/login");
      });
  }, [pathname, router]);

  function signIn(token, profile) {
    setSession(token, profile);
    setUser(profile);
    router.push(takeReturnTo() ?? "/dashboard");
  }

  /**
   * Replaces the cached profile after it is edited, so the name in the nav bar
   * changes without a reload and a refresh does not show the old one.
   */
  function updateUser(profile) {
    setUser(profile);
    setStoredUser(profile);
  }

  function signOut() {
    clearSession();
    // The next person to sign in on this browser must not see these counts.
    resetUsage();
    setUser(null);
    router.replace("/login");
  }

  return (
    <AuthContext.Provider value={{ user, loading, signIn, signOut, updateUser }}>
      {children}
    </AuthContext.Provider>
  );
}

export function useAuth() {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error("useAuth must be used inside AuthProvider");
  return ctx;
}
