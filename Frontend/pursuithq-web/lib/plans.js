// ---------------------------------------------------------------------------
// Student Pro, as the pages describe it.
//
// The amounts here are for display only. What anybody is charged is the
// Stripe price behind STRIPE_MONTHLY_PRICE_ID / STRIPE_SEMESTER_PRICE_ID, and
// Stripe's checkout page shows the real total with tax before anything is
// paid. Change a price in Stripe and here together.
// ---------------------------------------------------------------------------

export const PRO_MONTHLY = { plan: "monthly", price: "$7", per: "a month", note: "Cancel any time." };

export const SEMESTER_PASS = {
  plan: "semester",
  price: "$25",
  per: "once",
  note: "120 days of Student Pro. Doesn't renew.",
};

/** Free (once per account) and Pro (every month). Mirrors Plans in appsettings.json. */
export const PLAN_LIMITS = [
  { label: "AI study messages", free: "10 to start", pro: "300 a month" },
  { label: "Flashcard decks and practice tests", free: "2 to start", pro: "50 a month" },
  { label: "Homework problems", free: "3 to start", pro: "50 a month" },
  { label: "Resume checks", free: "1 to start", pro: "30 a month" },
  { label: "Resume-to-job matches", free: "1 to start", pro: "40 a month" },
  { label: "Syllabus imports", free: "3 a month", pro: "20 a month" },
];

export const PLAN_NAMES = {
  free: "Free",
  pro_monthly: "Student Pro (monthly)",
  semester_pass: "Student Pro (Semester Pass)",
};
