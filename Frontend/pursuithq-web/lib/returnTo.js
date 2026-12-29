// Where to go after signing in, when somebody was on their way somewhere: an
// invite link, or the photo page behind the homework QR code.
//
// Kept in sessionStorage rather than a ?next= parameter, so it survives going
// from sign-in to sign-up and back without every link carrying it, and the
// phone code stays out of addresses a server sees. Only these two shapes are
// honoured, so it can never send anybody off-site.

const RETURN_KEY = "pursuithq.returnTo";
const ALLOWED = [/^\/invite\/[A-Za-z0-9_-]{1,64}$/, /^\/phone#[A-Fa-f0-9]{64}$/];

export function rememberReturnTo(path) {
  try {
    sessionStorage.setItem(RETURN_KEY, path);
  } catch {
    // Storage can be off (private mode); they land on the dashboard instead.
  }
}

/** Before leaving for /login: keeps the scanned code, so nobody scans twice. */
export function rememberPhoneScan() {
  const { pathname, hash } = window.location;
  if (pathname === "/phone" && hash) rememberReturnTo(pathname + hash);
}

export function takeReturnTo() {
  try {
    const path = sessionStorage.getItem(RETURN_KEY);
    sessionStorage.removeItem(RETURN_KEY);
    return path && ALLOWED.some((shape) => shape.test(path)) ? path : null;
  } catch {
    return null;
  }
}
