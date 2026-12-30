'use client';

import { useEffect, useState } from "react";
import Link from "next/link";
import { usePathname } from "next/navigation";
import { useAuth } from "./AuthProvider";
import Avatar from "./Avatar";
import ProfilePanel from "./ProfilePanel";
import Wordmark from "./Wordmark";
import { useUnread } from "@/lib/useUnread";
import { useUsage } from "@/lib/useUsage";
import { useAppStatus } from "@/lib/useAppStatus";

const LINKS = [
  { href: "/dashboard", label: "Dashboard" },
  { href: "/calendar", label: "Calendar" },
  { href: "/courses", label: "Courses" },
  { href: "/study", label: "Study" },
  { href: "/assignments", label: "Assignments" },
  { href: "/resume", label: "Resume" },
  { href: "/students", label: "Students" },
];

/**
 * Links that live in the drawer only.
 *
 * On a wide screen these are reachable from the profile panel, which is a
 * hover-and-click affordance that does not survive the trip to a phone. Rather
 * than have the drawer be a subset of the app, it carries everything.
 */
const DRAWER_EXTRAS = [
  { href: "/pricing", label: "Student Pro" },
  { href: "/settings", label: "Settings" },
  { href: "/support", label: "Report a problem" },
];

export default function NavBar() {
  const { user, signOut } = useAuth();
  const pathname = usePathname();
  const [panelOpen, setPanelOpen] = useState(false);
  const [menuOpen, setMenuOpen] = useState(false);

  // Called unconditionally - hooks cannot sit behind the early return below,
  // and the hook itself does nothing until there is a signed-in user.
  const unread = useUnread();

  // Shared with every credit badge, so this costs no extra request. Until it
  // loads, for anybody already on Pro, and while Student Pro is not on sale,
  // there is no upgrade button.
  const { usage } = useUsage();
  const { billingOpen } = useAppStatus();
  const showUpgrade = usage && !usage.isPro && billingOpen;

  // Navigating closes the drawer. Without this, tapping a link slides the panel
  // shut only if the destination happens to unmount it, and the app looks stuck.
  useEffect(() => {
    setMenuOpen(false);
  }, [pathname]);

  // Escape closes it, and the page behind it does not scroll while it is open.
  // Both are things people try without thinking, and both are broken by default.
  useEffect(() => {
    if (!menuOpen) return;

    function onKey(e) {
      if (e.key === "Escape") setMenuOpen(false);
    }

    const previous = document.body.style.overflow;
    document.body.style.overflow = "hidden";
    document.addEventListener("keydown", onKey);

    return () => {
      document.body.style.overflow = previous;
      document.removeEventListener("keydown", onKey);
    };
  }, [menuOpen]);

  if (!user) return null;

  const waiting = unread.total + unread.connectionRequests;

  function isActive(href) {
    return pathname === href || pathname.startsWith(`${href}/`);
  }

  return (
    <>
      {/* Fixed heights, not padding: the messages page sizes itself to the
          viewport minus exactly 3.75rem / 4.5rem, and has to agree with this. */}
      {/* Sticky and slightly see-through, so the page scrolls under a frosted
          bar and the navigation is always one click away. */}
      <header className="nav-glass sticky top-0 z-40 border-b border-slate-200">
        <div className="mx-auto flex h-15 max-w-7xl items-stretch justify-between gap-3 px-4 sm:px-6 md:h-18">
          <div className="flex min-w-0 items-stretch gap-6">
            <Link href="/dashboard" className="flex shrink-0 items-center">
              <Wordmark />
            </Link>

            {/* The active page is marked with a rule along the bottom edge of
                the header rather than a filled pill: quieter, and it reads as
                a tab you are on rather than a button you pressed. */}
            {/* Only from xl (1280px) up: seven links, Upgrade, messages, a first
                name and Sign out need about 1,100px, and squeezed any tighter
                the last link runs into Upgrade. Narrower screens get the menu. */}
            <nav className="hidden items-stretch gap-0.5 xl:flex">
              {LINKS.map((link) => (
                <Link
                  key={link.href}
                  href={link.href}
                  aria-current={isActive(link.href) ? "page" : undefined}
                  className={`relative flex items-center whitespace-nowrap px-2.5 text-sm font-medium transition after:absolute after:inset-x-2.5 after:-bottom-px after:h-0.5 after:rounded-full ${
                    isActive(link.href)
                      ? "text-slate-900 after:bg-indigo-600"
                      : "text-slate-500 after:bg-transparent hover:text-slate-900"
                  }`}
                >
                  {link.label}
                </Link>
              ))}
            </nav>
          </div>

          <div className="flex shrink-0 items-center gap-1 sm:gap-2">
            {showUpgrade && (
              <Link
                href="/pricing"
                className={`hidden shrink-0 whitespace-nowrap rounded-full px-3.5 py-1.5 text-sm font-semibold transition-colors sm:inline-block ${
                  pathname === "/pricing"
                    ? "bg-indigo-600 text-white"
                    : "bg-indigo-50 text-indigo-700 ring-1 ring-inset ring-indigo-200 hover:bg-indigo-100"
                }`}
              >
                Upgrade
              </Link>
            )}

            <Link
              href="/messages"
              title={waiting > 0 ? `${waiting} waiting` : "Messages"}
              aria-label={waiting > 0 ? `Messages, ${waiting} waiting` : "Messages"}
              className={`relative rounded-md p-2 transition ${
                pathname.startsWith("/messages")
                  ? "bg-indigo-50 text-indigo-700"
                  : "text-slate-600 hover:bg-slate-100 hover:text-slate-900"
              }`}
            >
              <MessageIcon />

              {waiting > 0 && (
                <span
                  className="absolute right-1 top-1 block h-2.5 w-2.5 rounded-full bg-red-500 ring-2 ring-white"
                  aria-hidden="true"
                />
              )}
            </Link>

            <button
              onClick={() => setPanelOpen(true)}
              title="Your profile"
              className="flex items-center gap-2 rounded-full py-1 pl-1 pr-1 text-sm font-medium text-slate-700 transition hover:bg-slate-100 sm:pr-3"
            >
              <Avatar student={user} size={28} />
              <span className="hidden sm:inline">{user.firstName}</span>
            </button>

            {/* Wide screens keep sign-out where it has always been. */}
            <button
              onClick={signOut}
              className="ml-1 hidden border-l border-slate-200 py-1.5 pl-4 pr-1 text-sm font-medium text-slate-500 transition hover:text-slate-900 xl:block"
            >
              Sign out
            </button>

            {/* And narrow screens get everything behind this instead. */}
            <button
              onClick={() => setMenuOpen(true)}
              aria-label="Open menu"
              aria-expanded={menuOpen}
              className="rounded-md p-2 text-slate-600 transition hover:bg-slate-100 hover:text-slate-900 xl:hidden"
            >
              <MenuIcon />
            </button>
          </div>
        </div>
      </header>

      {/* ------------------------------------------------------------------
          The drawer.
          Kept mounted and slid off-screen rather than conditionally rendered,
          so opening and closing animate instead of snapping. pointer-events-none
          while closed, because an invisible panel that still swallows taps on
          the right edge of the screen is a maddening bug to track down.
      ------------------------------------------------------------------ */}
      <div
        className={`fixed inset-0 z-50 xl:hidden ${
          menuOpen ? "" : "pointer-events-none"
        }`}
        aria-hidden={!menuOpen}
      >
        <div
          onClick={() => setMenuOpen(false)}
          className={`absolute inset-0 bg-slate-900/40 transition-opacity duration-200 ${
            menuOpen ? "opacity-100" : "opacity-0"
          }`}
        />

        <nav
          className={`absolute right-0 top-0 flex h-full w-72 max-w-[85%] flex-col border-l border-slate-200 bg-white shadow-xl transition-transform duration-200 ease-out ${
            menuOpen ? "translate-x-0" : "translate-x-full"
          }`}
        >
          <div className="flex items-center justify-between border-b border-slate-200 px-4 py-3">
            <span className="text-sm font-semibold text-slate-900">Menu</span>

            <button
              onClick={() => setMenuOpen(false)}
              aria-label="Close menu"
              className="rounded-md p-2 text-slate-500 transition hover:bg-slate-100 hover:text-slate-900"
            >
              <CloseIcon />
            </button>
          </div>

          {/* Scrolls on its own, so a short phone in landscape can still reach
              the bottom of the list. */}
          <div className="flex-1 overflow-y-auto px-2 py-3">
            {LINKS.map((link) => (
              <Link
                key={link.href}
                href={link.href}
                className={`block rounded-md px-3 py-2.5 text-sm font-medium transition ${
                  isActive(link.href)
                    ? "bg-indigo-50 text-indigo-700"
                    : "text-slate-700 hover:bg-slate-100"
                }`}
              >
                {link.label}
              </Link>
            ))}

            <Link
              href="/messages"
              className={`flex items-center justify-between rounded-md px-3 py-2.5 text-sm font-medium transition ${
                isActive("/messages")
                  ? "bg-indigo-50 text-indigo-700"
                  : "text-slate-700 hover:bg-slate-100"
              }`}
            >
              Messages
              {waiting > 0 && (
                <span className="ml-2 rounded-full bg-red-500 px-2 py-0.5 text-xs font-semibold text-white">
                  {waiting > 99 ? "99+" : waiting}
                </span>
              )}
            </Link>

            <div className="my-2 border-t border-slate-200" />

            {/* Already on Pro: nothing to buy, so no Student Pro link. */}
            {DRAWER_EXTRAS.filter((link) => link.href !== "/pricing" || showUpgrade).map((link) => (
              <Link
                key={link.href}
                href={link.href}
                className={`block rounded-md px-3 py-2.5 text-sm font-medium transition ${
                  isActive(link.href)
                    ? "bg-indigo-50 text-indigo-700"
                    : "text-slate-700 hover:bg-slate-100"
                }`}
              >
                {link.label}
              </Link>
            ))}
          </div>

          <div className="border-t border-slate-200 p-3">
            <button
              onClick={signOut}
              className="w-full rounded-md border border-slate-300 px-3 py-2 text-sm font-medium text-slate-700 transition hover:bg-slate-50"
            >
              Sign out
            </button>
          </div>
        </nav>
      </div>

      <ProfilePanel open={panelOpen} onClose={() => setPanelOpen(false)} />
    </>
  );
}

function MessageIcon() {
  return (
    <svg
      width="20"
      height="20"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.8"
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
    >
      <path d="M21 11.5a8.4 8.4 0 0 1-9 8.4 8.9 8.9 0 0 1-4-.9L3 21l1.9-4.6A8.4 8.4 0 0 1 4 11.5a8.4 8.4 0 0 1 9-8.4 8.4 8.4 0 0 1 8 8.4Z" />
    </svg>
  );
}

function MenuIcon() {
  return (
    <svg
      width="22"
      height="22"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.8"
      strokeLinecap="round"
      aria-hidden="true"
    >
      <path d="M4 7h16M4 12h16M4 17h16" />
    </svg>
  );
}

function CloseIcon() {
  return (
    <svg
      width="20"
      height="20"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.8"
      strokeLinecap="round"
      aria-hidden="true"
    >
      <path d="M6 6l12 12M18 6L6 18" />
    </svg>
  );
}
