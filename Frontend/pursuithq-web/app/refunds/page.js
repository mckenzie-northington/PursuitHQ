/*
  STATUS OF THIS PAGE

  Written to match what the app does: Student Pro is sold through Stripe,
  monthly plans are cancelled in the Stripe customer portal (Settings → Plan
  & AI credits → Manage billing) and run to the end of the paid month, and
  refunds are issued by hand from the Stripe dashboard.

  It is not legal advice. Consumer rules on refunds and automatic renewal
  differ by place (some US states, the EU and the UK in particular), and the
  "if the law gives you more" paragraph is there so this page never promises
  less than the law requires. Have it read along with the terms.

  Keep it true. If the prices, the refund window or how cancelling works
  change, this page changes in the same commit - and so does the summary in
  app/terms/page.js ("Paid plans and refunds").
*/

import Link from "next/link";
import { SUPPORT_EMAIL, supportMailto } from "@/lib/support";

export const metadata = {
  title: "Refund and cancellation policy",
  description:
    "How cancelling Student Pro works, when you can get a refund, and who to contact about a payment.",
};

const LAST_UPDATED = "26 December 2026";

/** How many days after a first purchase a refund can be asked for, no questions asked. */
const REFUND_DAYS = 7;

const card = "rounded-xl border border-slate-200 bg-white p-5";
const link = "font-medium text-indigo-600 hover:text-indigo-700";

function Section({ id, title, children }) {
  return (
    <section id={id} className={`scroll-mt-24 ${card}`}>
      <h2 className="font-medium text-slate-900">{title}</h2>
      <div className="mt-3 space-y-3 text-sm leading-relaxed text-slate-700">{children}</div>
    </section>
  );
}

function Email({ subject }) {
  return (
    <a href={supportMailto(subject)} className={link}>
      {SUPPORT_EMAIL}
    </a>
  );
}

export default function RefundsPage() {
  return (
    <div className="mx-auto max-w-3xl px-6 py-10">
      <h1 className="font-serif text-3xl font-medium tracking-tight">Refund and cancellation policy</h1>
      <p className="mt-1 text-sm text-slate-600">Last updated {LAST_UPDATED}</p>

      <section className={`mt-6 ${card}`}>
        <div className="space-y-3 text-sm leading-relaxed text-slate-700">
          <p>The short version:</p>
          <ul className="list-disc space-y-1.5 pl-5">
            <li>You can cancel a monthly plan at any time, and keep Student Pro until the end of the month you paid for.</li>
            <li>
              Not happy with your first purchase? Ask within {REFUND_DAYS} days for a full refund.
            </li>
            <li>Charged by mistake? We refund that, whenever it happened.</li>
            <li>
              Anything about a payment: email <Email subject="Billing question" />.
            </li>
          </ul>
          <p>
            The free plan costs nothing and needs no refunds. Courses, the calendar, assignments and
            group chats are free on every plan.
          </p>
        </div>
      </section>

      <div className="mt-6 space-y-6">
        <Section id="plans" title="What you can buy">
          <ul className="list-disc space-y-1.5 pl-5">
            <li>
              <span className="font-medium text-slate-900">Student Pro, monthly:</span> $7 a month
              plus any sales tax. It renews every month until you cancel it.
            </li>
            <li>
              <span className="font-medium text-slate-900">Semester Pass:</span> $25 once, plus any
              sales tax, for 120 days of Student Pro. It does not renew.
            </li>
          </ul>
          <p>
            Payments are taken by Stripe. PursuitHQ never sees or stores your card details. The price
            and the tax are shown on Stripe&apos;s checkout page before you pay, and Stripe emails you
            a receipt.
          </p>
        </Section>

        <Section id="cancelling" title="Cancelling a monthly plan">
          <p>
            Go to{" "}
            <Link href="/settings#plan" className={link}>
              Settings → Plan &amp; AI credits
            </Link>{" "}
            and choose <span className="font-medium text-slate-900">Manage billing</span>. From there
            you can cancel in a couple of clicks; you don&apos;t need to email anyone.
          </p>
          <p>
            After you cancel, you are not charged again. Student Pro keeps working until the end of
            the month you have already paid for, and then your account moves to the free plan. Your
            courses, notes, flashcards and everything else you made stay exactly where they are.
          </p>
          <p>
            Deleting your account also cancels a monthly plan straight away, so you are never charged
            for an account that no longer exists.
          </p>
        </Section>

        <Section id="refunds" title={`Refunds within ${REFUND_DAYS} days of your first purchase`}>
          <p>
            If Student Pro isn&apos;t what you hoped, email us within {REFUND_DAYS} days of your first
            Student Pro payment - your first monthly payment, or your first Semester Pass - and we
            will refund it in full, including the tax. You don&apos;t need to give a reason.
          </p>
          <p>This applies once per person, to the first thing you buy.</p>
        </Section>

        <Section id="no-refunds" title="When we don't give refunds">
          <p>Outside the first {REFUND_DAYS} days, we don&apos;t refund:</p>
          <ul className="list-disc space-y-1.5 pl-5">
            <li>a monthly renewal you didn&apos;t cancel in time (cancel any time to stop the next one);</li>
            <li>the unused part of a month or of a Semester Pass;</li>
            <li>AI credits you didn&apos;t use. Credits are an allowance, not something you buy one by one.</li>
          </ul>
          <p>
            If something feels unfair anyway, write to us. We read every email and would rather sort
            it out than argue about it.
          </p>
        </Section>

        <Section id="mistakes" title="Billing mistakes">
          <p>We refund these whenever they happened:</p>
          <ul className="list-disc space-y-1.5 pl-5">
            <li>being charged twice for the same thing;</li>
            <li>being charged after you cancelled;</li>
            <li>paying but never getting Student Pro;</li>
            <li>Student Pro&apos;s AI features not working for a large part of the time you paid for.</li>
          </ul>
          <p>
            We also give a full refund, whenever it happened, if someone under 18 bought Student
            Pro without a parent or guardian&apos;s permission. The parent or guardian can email
            support to ask.
          </p>
        </Section>

        <Section id="after" title="What happens after a refund">
          <p>
            Refunds go back to the card or account you paid with. Stripe sends them straight away; your
            bank usually takes 5 to 10 business days to show them.
          </p>
          <p>
            A refunded plan ends straight away and your account moves to the free plan. Nothing you
            made is deleted.
          </p>
        </Section>

        <Section id="contact" title="Payment problems and how to ask">
          <p>
            For a refund, a charge you don&apos;t recognise, a card that keeps failing, or anything
            else about billing, email <Email subject="Billing question" />. Please include:
          </p>
          <ul className="list-disc space-y-1.5 pl-5">
            <li>the email address you use for PursuitHQ;</li>
            <li>what you bought and roughly when;</li>
            <li>what went wrong, or what you&apos;d like us to do.</li>
          </ul>
          <p>
            We aim to reply within 3 business days. Never send your card number or password by email -
            we will never ask for them.
          </p>
          <p>
            To update a card, see your invoices or cancel, you don&apos;t need to write:{" "}
            <Link href="/settings#plan" className={link}>
              Manage billing
            </Link>{" "}
            in Settings does all of that.
          </p>
          <p>
            Please write to us before disputing a charge with your bank. A dispute takes weeks, and we
            can usually fix the problem the same day.
          </p>
        </Section>

        <Section id="your-rights" title="If the law gives you more">
          <p>
            Where you live may give you more rights than this policy does - for example, a longer
            cooling-off period for online purchases. If it does, you get those rights too. Nothing
            here takes them away.
          </p>
        </Section>

        <Section id="changes" title="Changes to this policy">
          <p>
            If this policy changes, the new version applies to purchases made after the change. A
            purchase you already made keeps the policy that was here when you made it.
          </p>
        </Section>
      </div>

      <p className="mt-6 text-sm text-slate-600">
        See also the{" "}
        <Link href="/terms" className={link}>
          Terms of Service
        </Link>
        ,{" "}
        <Link href="/privacy" className={link}>
          Privacy Policy
        </Link>{" "}
        and{" "}
        <Link href="/pricing" className={link}>
          Student Pro
        </Link>
        .
      </p>
    </div>
  );
}
