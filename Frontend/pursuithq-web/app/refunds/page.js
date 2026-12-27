/*
  STATUS OF THIS PAGE

  Written to match what the app does: Student Pro is sold through Stripe,
  monthly plans are cancelled in the Stripe customer portal (Settings → Plan
  & AI credits → Manage billing) and run to the end of the paid month, and
  refunds are issued by hand from the Stripe dashboard. Sales go through
  Stripe Managed Payments, so Stripe is the seller of record, handles sales
  tax, and can receive refund requests itself (set to email the operator for
  approval first).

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
  title: "Refund and Cancellation Policy",
  description:
    "How to cancel Student Pro, when refunds are available, and how to contact us about a payment.",
};

const LAST_UPDATED = "27 December 2026";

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
      <h1 className="font-serif text-3xl font-medium tracking-tight">Refund and Cancellation Policy</h1>
      <p className="mt-1 text-sm text-slate-600">Last updated {LAST_UPDATED}</p>

      <section className={`mt-6 ${card}`}>
        <div className="space-y-3 text-sm leading-relaxed text-slate-700">
          <p>
            This policy explains how to cancel Student Pro and when you are entitled to a refund.
            In summary:
          </p>
          <ul className="list-disc space-y-1.5 pl-5">
            <li>
              You may cancel a monthly plan at any time. Student Pro remains active until the end of
              the billing period you have paid for.
            </li>
            <li>You may request a full refund within {REFUND_DAYS} days of your first purchase.</li>
            <li>Billing errors are refunded in full, whenever they occurred.</li>
            <li>Unused AI credits do not roll over.</li>
            <li>
              For any billing question, contact <Email subject="Billing question" />.
            </li>
          </ul>
          <p>
            The free plan involves no payment. Courses, the calendar, assignments and group chats
            are available on every plan.
          </p>
        </div>
      </section>

      <div className="mt-6 space-y-6">
        <Section id="plans" title="Plans and pricing">
          <ul className="list-disc space-y-1.5 pl-5">
            <li>
              <span className="font-medium text-slate-900">Student Pro Monthly:</span> $9 a month
              plus applicable sales tax, renewing automatically each month until cancelled.
            </li>
            <li>
              <span className="font-medium text-slate-900">Student Pro Semester (the &quot;Semester
              Pass&quot;):</span> a one-time payment of $29, plus applicable
              sales tax, for 120 days of Student Pro. It does not renew.
            </li>
          </ul>
          <p>
            AI credits refill each time a monthly plan renews, and every 30 days on Student Pro
            Semester (four full sets over the 120 days). Unused credits do not roll over: they
            expire at the next refill or when your plan ends, whichever comes first.
          </p>
          <p>
            Payments are processed by Stripe. We do not receive or store your card details. The price
            and any tax are shown on the checkout page before you pay. Stripe sends you a receipt by
            email, and we send a confirmation setting out your plan&apos;s renewal terms and how to
            cancel.
          </p>
          <p>
            Student Pro is sold through Stripe Managed Payments, so Stripe acts as the seller of
            record and handles sales tax. The charge appears on your statement as PURSUIT-HQ,
            sometimes with a prefix from Stripe or Link (for example, LINK.COM* PURSUIT-HQ).
          </p>
        </Section>

        <Section id="cancelling" title="Cancelling a monthly plan">
          <p>
            Go to{" "}
            <Link href="/settings#plan" className={link}>
              Settings → Plan &amp; AI credits
            </Link>{" "}
            and select <span className="font-medium text-slate-900">Manage billing</span>, where you
            can cancel your plan. You do not need to contact us to cancel.
          </p>
          <p>
            Once you cancel, you will not be charged again. Student Pro remains active until the end
            of the current billing period, after which your account moves to the free plan. Your
            courses, notes, flashcards and other content are not affected.
          </p>
          <p>
            Deleting your account cancels any monthly plan immediately, so you will not be charged
            again.
          </p>
        </Section>

        <Section id="refunds" title={`Refunds within ${REFUND_DAYS} days of your first purchase`}>
          <p>
            If you are not satisfied with Student Pro, contact us within {REFUND_DAYS} days of your
            first Student Pro payment (your first monthly payment or your first Semester Pass) and
            we will refund it in full, including tax. No reason is required.
          </p>
          <p>This refund is available once per person and applies only to your first purchase.</p>
        </Section>

        <Section id="no-refunds" title="Non-refundable charges">
          <p>After the first {REFUND_DAYS} days, the following are not refundable:</p>
          <ul className="list-disc space-y-1.5 pl-5">
            <li>monthly renewals that were not cancelled before the renewal date;</li>
            <li>any unused portion of a billing period or Semester Pass; and</li>
            <li>
              unused AI credits, including credits that expired at a refill or when your plan ended.
              They are a usage allowance rather than individual purchases.
            </li>
          </ul>
          <p>
            If you believe your situation warrants an exception, please contact us. We review every
            request individually.
          </p>
        </Section>

        <Section id="mistakes" title="Billing mistakes">
          <p>We will issue a full refund, whenever it occurred, if you were:</p>
          <ul className="list-disc space-y-1.5 pl-5">
            <li>charged more than once for the same purchase;</li>
            <li>charged after cancelling;</li>
            <li>charged without receiving Student Pro; or</li>
            <li>unable to use Student Pro&apos;s AI features for a substantial part of the period you paid for.</li>
          </ul>
          <p>
            We will also issue a full refund, whenever the purchase was made, if a person under 18
            bought Student Pro without a parent or guardian&apos;s permission. The parent or guardian
            may contact us to request it.
          </p>
        </Section>

        <Section id="after" title="After a refund">
          <p>
            Refunds are returned to your original payment method. Stripe processes them immediately,
            but your bank may take 5 to 10 business days to show the refund.
          </p>
          <p>
            A refunded plan ends immediately and your account moves to the free plan. Your content is
            not deleted.
          </p>
        </Section>

        <Section id="contact" title="Contacting us about billing">
          <p>
            To request a refund, query a charge you do not recognize, resolve a payment failure or
            ask any other billing question, email <Email subject="Billing question" />. Because
            Stripe is the seller of record, you can also contact Stripe about a charge. Stripe
            checks refund requests with us before deciding them. Please
            include:
          </p>
          <ul className="list-disc space-y-1.5 pl-5">
            <li>the email address you use for PursuitHQ;</li>
            <li>what you purchased and the approximate date; and</li>
            <li>a description of the issue or your request.</li>
          </ul>
          <p>
            We aim to respond within 3 business days. Never send your card number or password by
            email. We will never ask for them.
          </p>
          <p>
            You can update your payment method, view invoices or cancel at any time through{" "}
            <Link href="/settings#plan" className={link}>
              Manage billing
            </Link>{" "}
            in Settings.
          </p>
          <p>
            We ask that you contact us before disputing a charge with your bank, as we can usually
            resolve billing issues more quickly.
          </p>
        </Section>

        <Section id="your-rights" title="Your statutory rights">
          <p>
            The laws where you live may give you additional rights, such as a longer cancellation
            period for online purchases. This policy does not limit any rights you have under
            applicable law.
          </p>
        </Section>

        <Section id="changes" title="Changes to this policy">
          <p>
            We may update this policy from time to time. Changes apply only to purchases made after
            the updated policy is published. If we change the price of a monthly plan, we will email
            you at least 30 days before the new price applies to you. Earlier purchases remain subject to the policy in
            effect at the time of purchase.
          </p>
        </Section>
      </div>

      <p className="mt-6 text-sm text-slate-600">
        See also our{" "}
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
