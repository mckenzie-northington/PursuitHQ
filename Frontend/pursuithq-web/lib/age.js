// ---------------------------------------------------------------------------
// The sign-up age screen, on the website's side.
//
// The API is what enforces the age (AgePolicy.cs); this only decides what the
// page shows. It follows the FTC's description of a neutral age screen: ask
// for the full date of birth with nothing saying where the line is, and do
// not let somebody who was turned away simply go back and try another year.
// That last part can only ever be a speed bump - it lives in this browser -
// but it is the difference between a screen and a suggestion.
// ---------------------------------------------------------------------------

/** Mirrors AgePolicy.MinimumAge in the API. */
const MINIMUM_AGE = 16;

const BLOCK_KEY = "pursuithq.signupBlockedUntil";
const BLOCK_HOURS = 24;

/** Whole years on today's date for a "YYYY-MM-DD" birthday, or null for an impossible one. */
export function ageOf(isoDate) {
  const [y, m, d] = (isoDate || "").split("-").map(Number);
  if (!y || !m || !d) return null;

  const now = new Date();
  const today = [now.getFullYear(), now.getMonth() + 1, now.getDate()];
  const birthday = [y, m, d];

  const notYet = (a, b) => a[0] > b[0] || (a[0] === b[0] && (a[1] > b[1] || (a[1] === b[1] && a[2] > b[2])));
  if (notYet(birthday, today) || y < today[0] - 120) return null;

  let age = today[0] - y;
  // This year's birthday still to come: the same comparison without the year.
  if (m > today[1] || (m === today[1] && d > today[2])) age--;

  return age;
}

export function isOldEnough(isoDate) {
  const age = ageOf(isoDate);
  return age !== null && age >= MINIMUM_AGE;
}

/** Remembers, in this browser, that sign-up turned somebody away. */
export function blockSignup() {
  try {
    localStorage.setItem(BLOCK_KEY, String(Date.now() + BLOCK_HOURS * 60 * 60 * 1000));
  } catch {
    // Private browsing can refuse storage. The API still says no.
  }
}

export function isSignupBlocked() {
  try {
    return Number(localStorage.getItem(BLOCK_KEY) || 0) > Date.now();
  } catch {
    return false;
  }
}
