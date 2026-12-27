// ---------------------------------------------------------------------------
// Where people write for help: billing problems, refunds, anything a form
// cannot sort out.
//
// A real, monitored mailbox (confirmed 26 December 2026). The same address is
// typed out in app/terms, app/privacy and app/support; change them together.
// The refund policy promises a reply, and payment processors check that the
// support address on a site works.
// ---------------------------------------------------------------------------

export const SUPPORT_EMAIL = "support@pursuit-hq.com";

/** A mailto: link with the subject filled in, so billing emails are easy to spot. */
export function supportMailto(subject) {
  return `mailto:${SUPPORT_EMAIL}${subject ? `?subject=${encodeURIComponent(subject)}` : ""}`;
}
