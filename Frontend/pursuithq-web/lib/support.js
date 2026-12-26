// ---------------------------------------------------------------------------
// Where people write for help: billing problems, refunds, anything a form
// cannot sort out.
//
// The same placeholder is typed out in app/terms, app/privacy and
// app/support. Replace them all together with a real, monitored mailbox
// before taking payments: the refund policy promises a reply, and payment
// processors check that the support address on a site works.
// ---------------------------------------------------------------------------

export const SUPPORT_EMAIL = "support@pursuit-hq.com";

/** A mailto: link with the subject filled in, so billing emails are easy to spot. */
export function supportMailto(subject) {
  return `mailto:${SUPPORT_EMAIL}${subject ? `?subject=${encodeURIComponent(subject)}` : ""}`;
}
