import { Bricolage_Grotesque, DM_Sans } from "next/font/google";
import { AuthProvider } from "@/components/AuthProvider";
import DateOfBirthPrompt from "@/components/DateOfBirthPrompt";
import SiteFooter from "@/components/SiteFooter";
import { ThemeProvider } from "@/components/ThemeProvider";
import NavBar from "@/components/NavBar";
import TourGuide from "@/components/TourGuide";
import UpgradeModal from "@/components/UpgradeModal";
import VerifyEmailBanner from "@/components/VerifyEmailBanner";
import AiPausedBanner from "@/components/AiPausedBanner";
import "./globals.css";

/**
 * The two typefaces, shared by the landing page and the app.
 *
 * DM Sans is the working font: everything you read and click. Bricolage
 * Grotesque is only for headlines, big numbers and the wordmark - a display
 * face with some character, which is what keeps the app from looking like
 * every other dashboard. globals.css maps these onto Tailwind's font-sans and
 * font-serif (the name is historical: the headline face used to be a serif).
 *
 * next/font downloads them at build time and self-hosts them, so there is no
 * request to Google when somebody loads the site and no flash of fallback text.
 */
const sans = DM_Sans({
  subsets: ["latin"],
  variable: "--font-body",
  display: "swap",
});

const display = Bricolage_Grotesque({
  subsets: ["latin"],
  variable: "--font-display",
  display: "swap",
});

export const metadata = {
  title: "PursuitHQ - everything a semester actually consists of",
  description:
    "Courses, deadlines, the notes you study from, the people you study with, "
    + "and the resume you will need at the end of it. One place, built for students.",
};

/**
 * Stated rather than inherited.
 *
 * Without width=device-width a phone renders the page at about 980px and then
 * shrinks the picture, so every layout built for a narrow screen is thrown away
 * and all the text arrives too small to read. maximumScale is left alone on
 * purpose: blocking zoom is a real accessibility problem for anyone who needs
 * to enlarge something, and it buys nothing.
 */
export const viewport = {
  width: "device-width",
  initialScale: 1,
};

/**
 * Applies the saved theme before the page paints.
 *
 * React cannot do this: its first render happens after the browser has already
 * drawn, so a dark-mode user would get a white flash on every page load. This
 * runs synchronously in <head>, before anything is painted. It is wrapped in
 * try/catch because localStorage throws outright in some privacy modes, and a
 * theme preference is not worth a blank page.
 */
const themeScript = `
(function () {
  try {
    var saved = localStorage.getItem("pursuithq_theme") || "system";
    var dark = saved === "dark" ||
      (saved === "system" && window.matchMedia("(prefers-color-scheme: dark)").matches);
    if (dark) document.documentElement.classList.add("dark");
  } catch (e) {}
})();
`;

export default function RootLayout({ children }) {
  return (
    <html
      lang="en"
      className={`${sans.variable} ${display.variable}`}
      suppressHydrationWarning
    >
      <head>
        <script dangerouslySetInnerHTML={{ __html: themeScript }} />
      </head>
      <body className="min-h-screen bg-slate-50 text-slate-900 antialiased">
        <ThemeProvider>
          <AuthProvider>
            <NavBar />
            <VerifyEmailBanner />
            <AiPausedBanner />
            <main>{children}</main>
            <SiteFooter />

            {/* Inside AuthProvider, and outside <main>, so it survives moving
                between pages - which is the whole trick: the walkthrough
                navigates, and a card that unmounted on every route change
                could not. */}
            <TourGuide />

            {/* One for the whole app: lib/api.js announces every refused AI
                credit, so pages with AI buttons need nothing of their own. */}
            <UpgradeModal />

            {/* Accounts from before sign-up asked for a date of birth: asked
                once, over everything, until answered. */}
            <DateOfBirthPrompt />
          </AuthProvider>
        </ThemeProvider>
      </body>
    </html>
  );
}
