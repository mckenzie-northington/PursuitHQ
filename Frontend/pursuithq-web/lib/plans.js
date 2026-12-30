// ---------------------------------------------------------------------------
// Student Pro, as the pages describe it.
//
// The amounts here are for display only. What anybody is charged is the
// Stripe price behind STRIPE_MONTHLY_PRICE_ID / STRIPE_SEMESTER_PRICE_ID, and
// Stripe's checkout page shows the real total with tax before anything is
// paid. Change a price in Stripe and here together.
// ---------------------------------------------------------------------------

export const PRO_MONTHLY = {
  plan: "monthly",
  name: "Student Pro Monthly",
  price: "$9",
  per: "a month",
  note: "Best if you only need it for a month or two. Your AI credits refill each time it renews, and unused ones don't roll over. Cancel any time.",
  // Shown instead of the note while Student Pro is not on sale.
  soon: "For when you only need it for a month or two.",
};

export const SEMESTER_PASS = {
  plan: "semester",
  name: "Student Pro Semester",
  price: "$29",
  per: "once",
  // The saving is four monthly payments minus this price. Update it with either price.
  note: "Best for a whole semester. The same AI credits as Student Pro Monthly, refilled every 30 days: 4 full sets over 120 days. Unused credits don't roll over. Pay once, save $7 over four monthly payments, and nothing renews.",
  soon: "For a whole semester, with one payment and nothing to cancel.",
};

/** When Pro credits refill. Matches EntitlementService.PeriodFor, the terms and the refund policy. */
export const CREDIT_REFILLS =
  "Student Pro Monthly credits refill when your plan renews each month. Student Pro Semester credits refill every 30 days, starting from the day your plan begins. Unused credits don't roll over.";

/** Free (once per account) and Pro (every month). Mirrors Plans in appsettings.json. */
export const PLAN_LIMITS = [
  { label: "AI study messages", free: "10 total", pro: "300 a month" },
  { label: "Flashcard decks and practice tests", free: "2 total", pro: "50 a month" },
  { label: "Homework problems", free: "3 total", pro: "75 a month" },
  { label: "Resume checks", free: "1 total", pro: "15 a month" },
  { label: "Resume-to-job matches", free: "1 total", pro: "20 a month" },
  { label: "Syllabus imports", free: "2 total", pro: "10 a month" },
];

export const PLAN_NAMES = {
  free: "Free",
  pro_monthly: PRO_MONTHLY.name,
  semester_pass: SEMESTER_PASS.name,
};
