/*
  CONTACT ADDRESS: support@pursuit-hq.com is a real, monitored mailbox
  (confirmed 26 December 2026). These terms tell people to report abuse to it,
  so keep it read. The same address is in app/privacy/page.js and
  lib/support.js; change them together.
*/

/*
  STATUS OF THIS PAGE

  This is a starting draft, written from what the code in this repo actually
  does - the reporting paths that exist, what account deletion removes, what
  the app does and does not promise.

  It is not legal advice, and it was not written by a lawyer. Before real users
  rely on it, have somebody qualified read it. What a disclaimer of warranty or
  a limitation of liability is worth depends on where you and your users are,
  and this draft does not try to guess.

  Keep it true. If the rules or the enforcement tools change, this page changes
  in the same commit.
*/

/*
  THREE SECTIONS NEED A LAWYER MORE THAN THE REST OF THIS PAGE DOES

  "Copyright complaints", "Disagreements" and "Which law applies" were drafted
  to cover the right ground, not to be relied on as written:

  - The DMCA section describes the statutory notice and counter-notice process
    correctly, but safe harbour under section 512 requires a designated agent
    REGISTERED WITH THE US COPYRIGHT OFFICE at dmca.copyright.gov ($6, renewed
    every three years). Until that registration exists, this section describes a
    process that is being followed voluntarily - it does not buy the legal
    protection it looks like it buys.

  - The arbitration clause includes the carve-outs that make consumer
    arbitration clauses more likely to be enforced: a small-claims exception, an
    IP exception, no travel, and a thirty-day opt-out. Whether it is enforceable
    still depends on the user's state and on how notice was given. Note the
    practical trade: under AAA consumer rules the business pays most of the
    arbitration fees, so this clause can cost more to invoke than it saves.

  - Georgia is named as the governing law because that is where the project is
    run. CONFIRM THIS IS RIGHT before relying on it.
*/

export const metadata = {
  title: "Terms of Service",
  description:
    "The terms that govern your use of PursuitHQ, including eligibility, acceptable use, paid plans and dispute resolution.",
};

const LAST_UPDATED = "27 December 2026";

const SECTIONS = [
  { id: "what", title: "About PursuitHQ" },
  { id: "who", title: "Eligibility" },
  { id: "account", title: "Your account" },
  { id: "your-content", title: "Your content" },
  { id: "rules", title: "Acceptable use" },
  { id: "reporting", title: "Reporting and enforcement" },
  { id: "ownership", title: "Ownership and license" },
  { id: "ai", title: "AI features" },
  { id: "as-is", title: "Disclaimer of warranties and limitation of liability" },
  { id: "backups", title: "Keeping copies of your content" },
  { id: "paid", title: "Paid plans, billing and refunds" },
  { id: "closing", title: "Closing your account" },
  { id: "copyright", title: "Copyright complaints" },
  { id: "disputes", title: "Dispute resolution" },
  { id: "law", title: "Governing law" },
  { id: "changes", title: "Changes to these Terms" },
  { id: "contact", title: "Contact us" },
];

const card = "rounded-xl border border-slate-200 bg-white p-5";

/** One numbered section. The number comes from the list above, so the page and
 *  its contents can never drift apart. */
function Section({ id, number, title, children }) {
  return (
    <section id={id} className={`scroll-mt-24 ${card}`}>
      <h2 className="font-medium text-slate-900">
        <span className="text-slate-400">{number}.</span> {title}
      </h2>
      <div className="mt-3 space-y-3 text-sm leading-relaxed text-slate-700">
        {children}
      </div>
    </section>
  );
}

function Bullets({ items }) {
  return (
    <ul className="list-disc space-y-1.5 pl-5">
      {items.map((item, i) => (
        <li key={i}>{item}</li>
      ))}
    </ul>
  );
}

export default function TermsPage() {
  const n = (id) => SECTIONS.findIndex((s) => s.id === id) + 1;

  return (
    <div className="mx-auto max-w-3xl px-6 py-10">
      <h1 className="font-serif text-3xl font-medium tracking-tight">Terms of Service</h1>
      <p className="mt-1 text-sm text-slate-600">Last updated {LAST_UPDATED}</p>

      <section className={`mt-6 ${card}`}>
        <div className="space-y-3 text-sm leading-relaxed text-slate-700">
          <p>
            These Terms of Service (&quot;Terms&quot;) govern your use of PursuitHQ, including the
            website at pursuit-hq.com and the services behind it. By creating an account or using
            PursuitHQ, you agree to these Terms. If you do not agree, please do not use PursuitHQ.
          </p>
          <p>
            In these Terms, &quot;PursuitHQ&quot;, &quot;we&quot;, &quot;us&quot; and
            &quot;our&quot; refer to the operator of PursuitHQ, and &quot;you&quot; refers to the
            person using it. Please also read our{" "}
            <a href="/privacy" className="font-medium text-indigo-600 hover:text-indigo-700">
              Privacy Policy
            </a>{" "}
            and our{" "}
            <a href="/refunds" className="font-medium text-indigo-600 hover:text-indigo-700">
              Refund and Cancellation Policy
            </a>
            , which form part of these Terms.
          </p>
        </div>
      </section>

      <nav aria-label="Contents" className={`mt-6 ${card}`}>
        <h2 className="font-medium text-slate-900">Contents</h2>
        <ol className="mt-3 space-y-1.5 text-sm">
          {SECTIONS.map((section, i) => (
            <li key={section.id}>
              <a
                href={`#${section.id}`}
                className="text-slate-700 transition hover:text-indigo-700"
              >
                <span className="text-slate-400">{i + 1}.</span> {section.title}
              </a>
            </li>
          ))}
        </ol>
      </nav>

      <div className="mt-6 space-y-6">
        <Section id="what" number={n("what")} title="About PursuitHQ">
          <p>
            PursuitHQ is an online service that helps students organize their courses,
            assignments, study materials and career planning, and connect with other students.
          </p>
          <p>
            The core features of PursuitHQ are free. An optional paid plan, Student Pro, provides
            additional AI features, as described in section {n("paid")}.
          </p>
          <p>
            We continue to develop PursuitHQ, and features may be added, changed or removed over
            time.
          </p>
        </Section>

        <Section id="who" number={n("who")} title="Eligibility">
          <p>
            You must be at least 16 years old to create an account or use PursuitHQ. We ask for
            your date of birth when you register, and accounts created before we did so are asked
            for it once. If we learn that an account belongs to someone under 16, we will close
            it.
          </p>
          <p>
            Each person may hold one account. You may not create an account on behalf of another
            person or in another person&apos;s name.
          </p>
        </Section>

        <Section id="account" number={n("account")} title="Your account">
          <Bullets
            items={[
              "Provide your real name and an email address you control. Other users can see your name, and we use your email address to verify your account and to help you regain access to it.",
              "Keep your sign-in details confidential. You are responsible for activity on your account and must not allow anyone else to sign in as you.",
              "Use a password that you do not use for any other service. We strongly recommend turning on two-step verification in Settings.",
              "If you believe someone has accessed your account without permission, change your password immediately and contact us at the address in section " + n("contact") + ".",
            ]}
          />
        </Section>

        <Section id="your-content" number={n("your-content")} title="Your content">
          <p>
            You are responsible for the content you submit to PursuitHQ and for what you send to
            other users through it. This includes messages, attachments, group names and
            descriptions, notes on connection requests, profile information and uploaded files.
          </p>
          <p>
            Only upload content that you have the right to share. Do not upload course materials
            you have been asked not to distribute, work that belongs to someone else, or any file
            you do not have permission to share.
          </p>
          <p>
            Messages are delivered to their recipients when you send them. Once a message has been
            delivered, it cannot be withdrawn.
          </p>
        </Section>

        <Section id="rules" number={n("rules")} title="Acceptable use">
          <p>You must not use PursuitHQ to:</p>
          <Bullets
            items={[
              "harass or bully anyone, or repeatedly contact someone who does not wish to hear from you;",
              "threaten or encourage violence, including self-harm;",
              "post hate speech, including attacks on people based on race, ethnicity, national origin, religion, disability, sex, gender identity or sexual orientation;",
              "share sexual content involving minors in any form. We report such content to the appropriate authorities;",
              "send spam, bulk messages, unsolicited promotions or chain messages;",
              "impersonate any person, school or company, or PursuitHQ;",
              "share another person's private information, such as their address, phone number or student ID, without their consent;",
              "access or attempt to access accounts, conversations, files or data that are not yours, including by exploiting a vulnerability;",
              "upload malware or anything designed to damage devices, accounts or systems; or",
              "interfere with or disrupt the service, including by deliberately overloading it.",
            ]}
          />
          <p>
            If you discover a security vulnerability, please report it to us privately rather than
            exploiting it. We appreciate responsible disclosure.
          </p>
        </Section>

        <Section id="reporting" number={n("reporting")} title="Reporting and enforcement">
          <p>
            You can report messages and student profiles using the report option in the app. We
            review reports and may remove content and suspend or close accounts.
          </p>
          <p>
            We review reports as promptly as we can, but we do not provide round-the-clock
            moderation. If anyone is in immediate danger, or a situation involves a threat to
            someone&apos;s safety, please also contact your school or local emergency services.
          </p>
          <p>
            You can block another user at any time. Blocking takes effect immediately and does not
            require a review.
          </p>
          <p>
            If you breach section {n("rules")}, we may remove your content and suspend or close
            your account, depending on the circumstances. In serious cases we may act without prior
            warning.
          </p>
        </Section>

        <Section id="ownership" number={n("ownership")} title="Ownership and license">
          <p>
            You keep ownership of the content you create and upload, including your notes,
            resumes, study materials and messages.
          </p>
          <p>
            You grant us a limited license to store, process and display your content only as
            needed to provide PursuitHQ to you: for example, to show it to you and to the people
            you choose to share it with, and to process it with the AI features when you use them.
            We do not use your content to promote PursuitHQ, we do not show it to anyone you have
            not shared it with, and we do not sell or license it to anyone.
          </p>
        </Section>

        <Section id="ai" number={n("ai")} title="AI features">
          <p>
            Study chat, homework help, flashcard, quiz and study-guide generation, resume review, resume-to-job
            matching and syllabus import send the content you provide to Google&apos;s Gemini API
            for processing. We use a paid Gemini plan, under which Google states that it does not
            use prompts or responses to improve its products. Google may retain them for a limited
            period to detect abuse of its service and to meet legal obligations.
          </p>
          <p>
            By using these features, you agree to your content being processed in this way. Our{" "}
            <a href="/privacy#ai" className="font-medium text-indigo-600 hover:text-indigo-700">
              Privacy Policy
            </a>{" "}
            explains this in more detail.
          </p>
          <p>
            AI features are subject to the usage limits (&quot;AI credits&quot;) of your plan.
            AI-generated output may be inaccurate or incomplete. Please review it before relying on
            it. It is not professional, academic, career, legal or financial advice.
          </p>
        </Section>

        <Section
          id="as-is"
          number={n("as-is")}
          title="Disclaimer of warranties and limitation of liability"
        >
          <p>
            PursuitHQ is provided &quot;as is&quot; and &quot;as available&quot;, without
            warranties of any kind, whether express or implied. We do not guarantee that PursuitHQ
            will be available, uninterrupted or free of errors, that reminders and notifications
            will be delivered, or that your content will not be lost.
          </p>
          <p>
            We may modify, suspend or discontinue all or part of PursuitHQ at any time, and we may
            not always be able to give advance notice.
          </p>
          <p>
            To the fullest extent permitted by law, PursuitHQ is not liable for any loss or damage
            arising from your use of the service, including lost data, missed deadlines and
            reminders that are not delivered.
          </p>
        </Section>

        <Section id="backups" number={n("backups")} title="Keeping copies of your content">
          <p>
            PursuitHQ should not be the only place you keep important information. Please keep
            copies of your files and resumes elsewhere, and rely on your school&apos;s official
            systems for assignment deadlines.
          </p>
          <p>
            We do not guarantee backups of your content, and a self-service data export is not yet
            available. You can request a copy of your data as described in our Privacy Policy.
          </p>
        </Section>

        <Section id="paid" number={n("paid")} title="Paid plans, billing and refunds">
          <p>
            Student Pro, which provides additional AI credits, is available as Student Pro
            Monthly for $9 per month, or as Student Pro Semester (the &quot;Semester Pass&quot;) for
            $29, which provides 120 days of Student Pro. Applicable sales tax
            is added at checkout. Payments are processed by Stripe; we do not receive or store your
            card details.
          </p>
          <p>
            Student Pro includes a set number of AI credits for each AI feature, listed on the{" "}
            <a href="/pricing" className="font-medium text-indigo-600 hover:text-indigo-700">
              pricing page
            </a>
            . With Student Pro Monthly, you receive a full set when your plan starts and another
            each time it renews. With Student Pro Semester, you receive a full set when your plan
            starts and another every 30 days until it ends, which is four sets over the 120 days.
            Unused credits do not roll over: they expire at the next refill or when your plan ends,
            whichever comes first. Credits have no cash value and cannot be transferred to another
            account. The one-time AI credits on the free plan do not refill.
          </p>
          <p>
            Student Pro is sold through Stripe Managed Payments. Stripe acts as the seller of record
            for your purchase and is responsible for calculating, collecting and paying any sales
            tax on it. Your bank or card statement shows the charge as PURSUIT-HQ, sometimes with a
            prefix from Stripe or Link (for example, LINK.COM* PURSUIT-HQ).
          </p>
          <p>
            Monthly plans renew automatically each month until cancelled. Before you subscribe, we
            ask you to agree to these renewal terms separately, and after you subscribe we email you
            a confirmation setting out the price, the renewal terms and how to cancel. You can
            cancel online at any time in Settings → Plan &amp; AI credits → Manage billing, and your
            plan stays active until the end of the billing period you have paid for. Semester
            Passes do not renew.
          </p>
          <p>
            If we change the price of a monthly plan, we will email you at least 30 days before the
            new price applies to you. If you do not want to pay the new price, you can cancel before
            it takes effect. Price changes never apply to a Semester Pass you have already bought.
          </p>
          <p>
            If you are under 18, you must have permission from a parent or guardian before buying
            Student Pro, and they should make or approve the payment. By buying Student Pro, you
            confirm that you are 18 or older or that you have that permission. If someone under 18
            made a purchase without permission, a parent or guardian may contact us for a full
            refund.
          </p>
          <p>
            You may request a full refund within 7 days of your first purchase, and billing errors
            are refunded whenever they occurred. Our{" "}
            <a href="/refunds" className="font-medium text-indigo-600 hover:text-indigo-700">
              Refund and Cancellation Policy
            </a>{" "}
            sets out the details. For billing questions, contact{" "}
            <a
              href="mailto:support@pursuit-hq.com?subject=Billing%20question"
              className="font-medium text-indigo-600 hover:text-indigo-700"
            >
              support@pursuit-hq.com
            </a>
            .
          </p>
        </Section>

        <Section id="closing" number={n("closing")} title="Closing your account">
          <p>
            You may delete your account at any time from Settings. Deleting your account
            permanently removes your account data and the files stored for you, including study
            materials, message attachments and your profile photo, and cancels any active monthly
            plan. Deletion cannot be undone, so please download anything you wish to keep first.
          </p>
          <p>
            Messages you have already sent remain in their recipients&apos; conversations, shown as
            coming from a deleted account. Deleting your account cannot recall messages that have
            already been delivered.
          </p>
          <p>
            We may suspend or close your account if you breach these Terms, or if PursuitHQ is
            discontinued.
          </p>
        </Section>

        <Section id="copyright" number={n("copyright")} title="Copyright complaints">
          <p>
            We respect intellectual property rights and respond to notices of alleged copyright
            infringement in accordance with the Digital Millennium Copyright Act (&quot;DMCA&quot;).
          </p>

          <p className="font-medium text-slate-900">Submitting a notice</p>
          <p>
            If you believe material on PursuitHQ infringes a copyright you own or are authorized to
            enforce, send a notice to the address below. To be valid under the DMCA, it must
            include:
          </p>
          <Bullets
            items={[
              "your physical or electronic signature;",
              "identification of the copyrighted work you claim has been infringed (a list is acceptable if there are several);",
              "identification of the material on PursuitHQ, with enough detail for us to locate it, such as the conversation, course or file name;",
              "your contact details, including an email address, postal address and telephone number;",
              "a statement that you believe in good faith that the use is not authorized by the copyright owner, its agent or the law; and",
              "a statement that the information in the notice is accurate and, under penalty of perjury, that you are the copyright owner or authorized to act on the owner's behalf.",
            ]}
          />
          <p>
            We may not be able to act on a notice that does not include all of this information.
          </p>

          <p className="font-medium text-slate-900">Our response</p>
          <p>
            When we receive a valid notice, we will remove or disable access to the material and
            notify the user who uploaded it, including a copy of the notice.
          </p>

          <p className="font-medium text-slate-900">Counter-notices</p>
          <p>
            If your material was removed and you believe this was a mistake, you may send a
            counter-notice. It must include your signature; identification of the material and
            where it appeared; a statement under penalty of perjury that you believe in good faith
            the material was removed by mistake or misidentification; your contact details; and
            your consent to the jurisdiction of the federal court for the district where you live,
            or, if you live outside the United States, for the district where PursuitHQ is
            operated.
          </p>
          <p>
            We will forward a valid counter-notice to the person who submitted the original notice.
            Unless they file a court action within ten to fourteen business days, we may restore
            the material.
          </p>
          <p>
            Under the DMCA, anyone who knowingly misrepresents that material is infringing, or that
            it was removed by mistake, may be liable for damages, including legal costs.
          </p>

          <p className="font-medium text-slate-900">Repeat infringers</p>
          <p>
            We close the accounts of users who repeatedly infringe copyright, where appropriate.
          </p>

          <div className="rounded-md border border-amber-300 bg-amber-50 px-4 py-3 text-sm leading-relaxed text-amber-900">
            <p className="font-medium">Where to send notices</p>
            <p className="mt-1">
              Send copyright notices and counter-notices to{" "}
              <a href="mailto:support@pursuit-hq.com" className="font-medium underline">
                support@pursuit-hq.com
              </a>{" "}
              with &quot;DMCA&quot; in the subject line.
            </p>
          </div>
        </Section>

        <Section id="disputes" number={n("disputes")} title="Dispute resolution">
          <p className="font-medium text-slate-900">Informal resolution</p>
          <p>
            Before starting any formal proceeding, please contact us at{" "}
            <a
              href="mailto:support@pursuit-hq.com"
              className="font-medium text-indigo-600 hover:text-indigo-700"
            >
              support@pursuit-hq.com
            </a>{" "}
            and allow us 30 days to try to resolve the matter informally.
          </p>

          <p className="font-medium text-slate-900">Arbitration</p>
          <p>
            If a dispute is not resolved informally, you and PursuitHQ agree to resolve it by
            binding individual arbitration rather than in court, under the Consumer Arbitration
            Rules of the American Arbitration Association. The arbitration will take place where
            you live, or by video conference or written submissions, at your choice. You will not
            be required to travel.
          </p>

          <p className="font-medium text-slate-900">Exceptions</p>
          <Bullets
            items={[
              "Small claims: either party may bring an individual claim in small claims court instead of arbitration.",
              "Intellectual property: claims concerning copyright, trademarks or trade secrets may be brought in court.",
              "Any claim that a court determines cannot be arbitrated.",
            ]}
          />

          <p className="font-medium text-slate-900">No class actions</p>
          <p>
            Claims may only be brought on an individual basis. Neither party will bring a class,
            collective or representative action, and an arbitrator may not combine claims or award
            relief to anyone who is not a party. If this restriction is found unenforceable for a
            particular claim, that claim will proceed in court, and the rest of this section will
            continue to apply to all other claims.
          </p>

          <p className="font-medium text-slate-900">Opting out of arbitration</p>
          <p>
            You may opt out of arbitration within 30 days of creating your account by emailing{" "}
            <a
              href="mailto:support@pursuit-hq.com"
              className="font-medium text-indigo-600 hover:text-indigo-700"
            >
              support@pursuit-hq.com
            </a>{" "}
            from your account email address with the subject &quot;Arbitration opt-out&quot;.
            Opting out does not affect your account or any feature. If you opt out, disputes will
            be resolved in court, and the class action restriction above will not apply to you.
          </p>
          <p>
            If we change this section, the change will not apply to a dispute you have already
            raised, and you will have a new 30-day period from the date of the change to opt out.
          </p>
        </Section>

        <Section id="law" number={n("law")} title="Governing law">
          <p>
            These Terms are governed by the laws of the State of Georgia, United States, without
            regard to its conflict-of-law rules. Any matter that is heard in court rather than in
            arbitration will be heard in the courts of Georgia.
          </p>
          <p>
            If the consumer protection laws where you live give you rights that cannot be waived,
            those rights continue to apply, and nothing in these Terms is intended to limit them.
          </p>
          <p>
            If any part of these Terms is found to be unenforceable, the remaining parts will remain
            in effect.
          </p>
        </Section>

        <Section id="changes" number={n("changes")} title="Changes to these Terms">
          <p>
            We may update these Terms from time to time. When we do, we will change the &quot;Last
            updated&quot; date at the top of this page. By continuing to use PursuitHQ after a
            change takes effect, you accept the updated Terms.
          </p>
          <p>
            If you do not agree to a change, you may close your account as described in section{" "}
            {n("closing")}.
          </p>
        </Section>

        <Section id="contact" number={n("contact")} title="Contact us">
          <p>
            If you have questions about these Terms, need to raise a concern, or wish to report a
            security issue privately, contact us at{" "}
            <a
              href="mailto:support@pursuit-hq.com"
              className="font-medium text-indigo-600 hover:text-indigo-700"
            >
              support@pursuit-hq.com
            </a>
            .
          </p>
        </Section>
      </div>

      <p className="mt-6 text-sm text-slate-600">
        See also our{" "}
        <a href="/privacy" className="font-medium text-indigo-600 hover:text-indigo-700">
          Privacy Policy
        </a>{" "}
        and{" "}
        <a href="/refunds" className="font-medium text-indigo-600 hover:text-indigo-700">
          Refund and Cancellation Policy
        </a>
        .
      </p>
    </div>
  );
}
