/*
  CONTACT ADDRESS: support@pursuit-hq.com is a real, monitored mailbox
  (confirmed 26 December 2026). The same address is in app/terms/page.js and
  lib/support.js; change them together.
*/

/*
  STATUS OF THIS PAGE

  This is a starting draft. It was written from what the code in this repo
  actually does - what is stored, which third parties it is sent to, what the
  account-deletion path removes - and not from a template.

  It is not legal advice, and it was not written by a lawyer. Before real users
  rely on it, have somebody qualified read it. Requirements differ depending on
  where your users are (FERPA, GDPR, state privacy laws), and this draft makes
  no attempt to guess which apply to you.

  Keep it true. If a feature changes what is collected or where it is sent,
  this page changes in the same commit.
*/

export const metadata = {
  title: "Privacy Policy",
  description:
    "How PursuitHQ collects, uses and protects your personal information, and the choices and rights you have.",
};

const LAST_UPDATED = "27 December 2026";

const SECTIONS = [
  { id: "who", title: "Who we are" },
  { id: "you-give", title: "Information you provide" },
  { id: "you-make", title: "Information created as you use PursuitHQ" },
  { id: "ai", title: "AI features and Google" },
  { id: "use", title: "How we use your information" },
  { id: "third-parties", title: "Service providers" },
  { id: "not-done", title: "Our commitments" },
  { id: "others-see", title: "Information visible to other users" },
  { id: "your-choices", title: "Your choices" },
  { id: "security", title: "Security" },
  { id: "retention", title: "Data retention" },
  { id: "rights", title: "Your privacy rights" },
  { id: "dnt", title: "Do Not Track signals" },
  { id: "international", title: "Where your information is processed" },
  { id: "age", title: "Age requirement" },
  { id: "changes", title: "Changes to this policy" },
  { id: "contact", title: "Contact us" },
];

const card = "rounded-xl border border-slate-200 bg-white p-5";

/*
  The summary table - a "privacy nutrition label".

  It puts the facts most people care about in one place. Every row here is answered properly further down, and
  every row is a claim checked against the code rather than an aspiration. If a
  feature ever makes one of these false, this table is wrong and has to change
  in the same commit as the feature.
*/
const LABEL = [
  ["Sale of personal information", "We never sell your information or share it for advertising."],
  ["Advertising, tracking pixels and third-party embeds", "None."],
  ["Analytics or session recording", "None."],
  ["Cookies", "No third-party or advertising cookies. Your browser stores only your sign-in token and theme preference."],
  ["Information sent to AI providers", "Only content you submit to an AI feature, and only to Google Gemini."],
  ["Used to train AI models", "No. Our paid Gemini plan excludes your content from model training."],
  ["Visible to other students", "Only what you send them, and your directory listing if you turn it on."],
  ["Email address shown to others", "Never."],
  ["Account deletion", "Available at any time in Settings, immediately and permanently."],
  ["Copy of your data", "Available on request by email."],
  ["Encryption in transit", "Yes, for all connections."],
  ["Two-step verification", "Available, and recommended."],
  ["Payment details", "Processed by Stripe. We never receive or store your card number."],
  ["Minimum age", "16."],
];

function NutritionLabel() {
  return (
    <section aria-labelledby="at-a-glance" className={`mt-6 ${card}`}>
      <h2 id="at-a-glance" className="font-medium text-slate-900">
        At a glance
      </h2>
      <p className="mt-2 text-sm text-slate-600">
        A summary of our key practices. Each is explained in full below.
      </p>

      <dl className="mt-4 divide-y divide-slate-100 text-sm">
        {LABEL.map(([question, answer]) => (
          <div
            key={question}
            className="grid gap-1 py-2.5 sm:grid-cols-[minmax(0,2fr)_minmax(0,3fr)] sm:gap-4"
          >
            <dt className="text-slate-600">{question}</dt>
            <dd className="font-medium text-slate-900">{answer}</dd>
          </div>
        ))}
      </dl>
    </section>
  );
}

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

export default function PrivacyPage() {
  const n = (id) => SECTIONS.findIndex((s) => s.id === id) + 1;
  const mail = (
    <a
      href="mailto:support@pursuit-hq.com"
      className="font-medium text-indigo-600 hover:text-indigo-700"
    >
      support@pursuit-hq.com
    </a>
  );

  return (
    <div className="mx-auto max-w-3xl px-6 py-10">
      <h1 className="font-serif text-3xl font-medium tracking-tight">Privacy Policy</h1>
      <p className="mt-1 text-sm text-slate-600">Last updated {LAST_UPDATED}</p>

      <section className={`mt-6 ${card}`}>
        <div className="space-y-3 text-sm leading-relaxed text-slate-700">
          <p>
            This Privacy Policy explains what personal information PursuitHQ collects, how we use
            it, who we share it with, and the choices and rights you have. It applies to the
            PursuitHQ website at pursuit-hq.com and the services behind it.
          </p>
          <p>
            Please pay particular attention to{" "}
            <a href="#ai" className="font-medium text-indigo-600 hover:text-indigo-700">
              section {n("ai")}
            </a>
            . When you use an AI feature, the content you provide is sent to Google for
            processing. We use a paid service under which Google does not use that content to
            train its models, but the content does leave PursuitHQ.
          </p>
        </div>
      </section>

      <NutritionLabel />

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
        <Section id="who" number={n("who")} title="Who we are">
          <p>
            PursuitHQ is operated by an independent developer based in the State of Georgia,
            United States. In this policy, &quot;PursuitHQ&quot;, &quot;we&quot;, &quot;us&quot;
            and &quot;our&quot; refer to the operator of PursuitHQ.
          </p>
          <p>
            This policy covers the PursuitHQ website and its API. It does not cover third-party
            websites that you may visit through links in the app.
          </p>
        </Section>

        <Section id="you-give" number={n("you-give")} title="Information you provide">
          <p>When you create an account, we collect:</p>
          <Bullets
            items={[
              "your first and last name;",
              "your email address, which is also your sign-in name;",
              "your password, which is stored only as a one-way PBKDF2 hash. We cannot see or recover the password itself;",
              "your time zone, so that due dates and reminders appear at the correct local time;",
              "your date of birth, to confirm that you meet our minimum age and to tell you when a purchase requires a parent or guardian's permission. It is never shown to other users; and",
              "the date your account was created.",
            ]}
          />
          <p>
            You may also choose to add your school, major, graduation year, education level and a
            profile photo. These are optional.
          </p>
          <p className="font-medium text-slate-900">Payment information</p>
          <p>
            If you buy Student Pro, you enter your payment details on Stripe&apos;s checkout page,
            not on PursuitHQ. We do not receive or store your card number. We keep only the
            information needed to manage your plan: your Stripe customer and subscription
            identifiers, your plan, its status and renewal or end date, and a record of any
            Semester Pass purchases. When you agree to automatic renewal, or confirm that a parent or
            guardian has given you permission to buy, the time you did so is saved with your payment
            in Stripe.
          </p>
          <p className="font-medium text-slate-900">Support requests and reports</p>
          <p>
            If you contact us, use the &quot;Report a problem&quot; form, or report another user,
            we keep the information you send us. A report about a message includes a copy of that
            message so that we can review it.
          </p>
        </Section>

        <Section id="you-make" number={n("you-make")} title="Information created as you use PursuitHQ">
          <p>We store the content you create or upload, including:</p>
          <p className="font-medium text-slate-900">Coursework</p>
          <Bullets
            items={[
              "courses and class schedules;",
              "assignments, including due dates and any grades you record;",
              "calendar events and notes; and",
              "study materials you upload, such as PDF, Word, PowerPoint, Excel, text and image files.",
            ]}
          />
          <p className="font-medium text-slate-900">Study tools</p>
          <Bullets
            items={[
              "flashcard decks, quizzes and your quiz attempts;",
              "study guides and study-chat conversations; and",
              "study sessions.",
            ]}
          />
          <p className="font-medium text-slate-900">Career</p>
          <Bullets
            items={[
              "resumes and their contents;",
              "goals, skills and certifications; and",
              "job postings you save.",
            ]}
          />
          <p className="font-medium text-slate-900">Connections and messages</p>
          <Bullets
            items={[
              "connection requests and any note attached to them;",
              "direct and group messages, reactions and attachments; and",
              "group names, descriptions and photos.",
            ]}
          />
          <p className="font-medium text-slate-900">Read receipts and typing indicators</p>
          <p>
            Within a conversation, other participants can see how far you have read and when you
            are typing.
          </p>
          <p className="font-medium text-slate-900">Usage and settings</p>
          <p>
            We record how many AI credits you have used in each period, so that we can apply the
            limits of your plan, and we store your notification preferences.
          </p>
        </Section>

        <Section id="ai" number={n("ai")} title="AI features and Google">
          <p>
            Six features send content to Google&apos;s Gemini API for processing: study chat;
            homework help, including any photo or PDF of a problem; flashcard, quiz and study-guide
            generation; resume review; resume-to-job matching; and
            syllabus import. Only the content you submit to these features is sent. No other part
            of PursuitHQ sends your data to Google. We don&apos;t keep a homework photo or PDF after it
            has been read, only the text of the problem with its hints and solution. A photo sent from
            your phone with a QR code is held on our server until your computer collects it, and is
            deleted then, or shortly after your phone disconnects, an hour after the last photo.
          </p>

          <div className="rounded-md border border-indigo-200 bg-indigo-50 px-4 py-3 text-sm leading-relaxed text-indigo-900">
            <p className="font-medium">
              We use a paid Gemini plan. Under that plan, Google states that it does not use
              prompts or responses to improve its products or train its models.
            </p>
            <p className="mt-2">
              Google may retain prompts and responses for a limited period to detect abuse of its
              service and to meet legal obligations.
            </p>
          </div>

          <p className="font-medium text-slate-900">What this means for you</p>
          <p>
            Once content has been sent to Google, deleting it from PursuitHQ does not remove
            Google&apos;s copy. Use the AI features for your own coursework and resume, and do not
            submit confidential material such as an employer&apos;s internal documents,
            unpublished course materials or anything covered by a confidentiality agreement.
          </p>
          <p>
            The AI features are optional. All other features, including courses, assignments, the
            calendar and messaging, work without them.
          </p>
          <p className="font-medium text-slate-900">Your data stays separate</p>
          <p>
            A request to an AI feature includes only the data of the user making it. Other users&apos;
            content is never included in your requests, and yours is never included in theirs.
          </p>
        </Section>

        <Section id="use" number={n("use")} title="How we use your information">
          <p>We use your information only to:</p>
          <Bullets
            items={[
              "provide PursuitHQ to you, including storing your content and showing it to you and to the people you share it with;",
              "run the AI features when you ask for them, as described in section " + n("ai") + ";",
              "send the emails you need or have chosen, such as verification, password resets, reminders, notifications and purchase confirmations;",
              "manage your plan and payments, including Student Pro, refunds and billing questions;",
              "apply the usage limits of your plan;",
              "keep PursuitHQ secure, prevent abuse and enforce our Terms of Service, including reviewing reports; and",
              "comply with our legal obligations.",
            ]}
          />
          <p>
            Where the GDPR or a similar law applies, we rely on these legal bases: performance of
            our contract with you, for providing the service and processing payments; our
            legitimate interests, for security, abuse prevention and improving reliability; your
            consent, for optional emails, which you can withdraw at any time in Settings; and legal
            obligation, where the law requires us to keep or disclose information.
          </p>
        </Section>

        <Section id="third-parties" number={n("third-parties")} title="Service providers">
          <p>
            We use the following service providers to operate PursuitHQ. They process your
            information on our behalf:
          </p>
          <Bullets
            items={[
              "Google (Gemini API): processes content submitted to the AI features, as described in section " + n("ai") + ".",
              "Resend: sends emails, including assignment reminders, message and connection notifications, email verification, password resets and purchase confirmations. Resend processes your email address and the content of those emails.",
              "Neon: hosts our PostgreSQL database, which holds most of the information described in sections " + n("you-give") + " and " + n("you-make") + ".",
              "Cloudflare R2: stores uploaded files, including study materials, message attachments and profile photos.",
              "Vercel: hosts the PursuitHQ website.",
              "Render: hosts the PursuitHQ API.",
              "Stripe: processes payments for Student Pro. Stripe receives your name, email address, payment details and billing address, and keeps the payment records it is legally required to keep. Through Stripe Managed Payments, Stripe also acts as the seller of record and handles sales tax.",
            ]}
          />
          <p>
            Each provider has its own privacy policy. None of them receives your information for
            its own advertising or marketing purposes.
          </p>
          <p>
            We may also disclose information if required to do so by law, or where necessary to
            protect the safety of our users or others.
          </p>
        </Section>

        <Section id="not-done" number={n("not-done")} title="Our commitments">
          <Bullets
            items={[
              "We do not show advertising in PursuitHQ.",
              "We do not sell or rent your personal information, or share it with anyone for marketing purposes.",
              "We do not use analytics tools, tracking pixels, third-party embeds or advertising cookies.",
              "We do not display a cookie banner because we do not use cookies that require consent. Your browser stores only your sign-in token and your light or dark theme preference.",
              "Notification emails tell you who sent you a message, but never include the message itself.",
              "Images you upload are re-encoded on our servers, which removes embedded metadata such as GPS location.",
              "Uploaded files are never publicly accessible. Every download checks that you are signed in and permitted to access the file.",
            ]}
          />
        </Section>

        <Section id="others-see" number={n("others-see")} title="Information visible to other users">
          <p className="font-medium text-slate-900">Student directory</p>
          <p>
            You are not listed in the student directory unless you turn on &quot;Let other students
            find me&quot; in Settings. If you do, other students can see your name, school and
            year. Your email address is never shown to other users.
          </p>
          <p className="font-medium text-slate-900">Conversations</p>
          <p>
            Participants in a conversation can see your messages, attachments, reactions, read
            receipts and typing indicator. Group members can see the group&apos;s name, description
            and photo.
          </p>
          <p className="font-medium text-slate-900">Connection requests</p>
          <p>A note you attach to a connection request is visible to its recipient.</p>
          <p className="font-medium text-slate-900">Blocking</p>
          <p>You can block another user at any time.</p>
        </Section>

        <Section id="your-choices" number={n("your-choices")} title="Your choices">
          <p className="font-medium text-slate-900">Deleting your account</p>
          <p>
            You can delete your account at any time from Settings. This permanently removes your
            account information and the files stored for you, including study materials, message
            attachments and your profile photo. Deletion cannot be undone, so please keep a copy of
            anything you want first.
          </p>
          <p>
            Messages you have already sent remain in the recipients&apos; conversations, so that
            those conversations stay intact. They are no longer linked to you and are shown as
            coming from a deleted account. Files attached to those messages are deleted.
          </p>
          <p className="font-medium text-slate-900">Settings</p>
          <p>In Settings, you can change:</p>
          <Bullets
            items={[
              "which emails we send you, or turn them off;",
              "your time zone;",
              "whether other students can find you; and",
              "your password and two-step verification.",
            ]}
          />
          <p className="font-medium text-slate-900">Requesting a copy of your data</p>
          <p>
            A self-service export is not yet available. To request a copy of your data, email{" "}
            {mail}. We will respond within 30 days.
          </p>
        </Section>

        <Section id="security" number={n("security")} title="Security">
          <p>We protect your information with measures including:</p>
          <Bullets
            items={[
              "encryption of all data in transit;",
              "password hashing with PBKDF2, so passwords are never stored in readable form;",
              "optional two-step verification with an authenticator app, which we strongly recommend;",
              "access controls that limit every request to the signed-in user's own data, and conversations to their members;",
              "rate limits on sign-in, registration and AI features; and",
              "safeguards that stop text inside uploaded files from altering how the AI features behave.",
            ]}
          />
          <p>
            No method of transmission or storage is completely secure, and we cannot guarantee the
            security of your information. To help protect your account, use a unique password,
            turn on two-step verification, and avoid storing highly sensitive information in
            PursuitHQ.
          </p>
        </Section>

        <Section id="retention" number={n("retention")} title="Data retention">
          <p>
            We keep your information for as long as your account exists, so that it remains
            available to you. We do not automatically delete content after a set period.
          </p>
          <Bullets
            items={[
              "When you delete your account, your information and files are deleted immediately, except for messages already delivered to other users, as described in section " + n("your-choices") + ".",
              "When you delete an individual item, such as a course, note, file or resume, it is deleted immediately.",
              "Records that a notification was sent, which prevent duplicate reminders, are kept while your account exists. They record when an email was sent, not its content.",
              "We keep an anonymous count of accounts created and deleted, recording only the date and the type of event. It contains no name, email address or account identifier and cannot be linked to you.",
            ]}
          />
          <p className="font-medium text-slate-900">Service providers</p>
          <p>
            Deletion in PursuitHQ does not immediately remove copies held by the providers listed
            in section {n("third-parties")}. Database backups at Neon, email logs at Resend,
            payment records at Stripe and abuse-monitoring logs at Google are kept according to
            each provider&apos;s own retention policies, so deleted information may remain in
            their systems for a limited time.
          </p>
        </Section>

        <Section id="rights" number={n("rights")} title="Your privacy rights">
          <p>
            Depending on where you live, laws such as the GDPR in the European Union and United
            Kingdom, or state privacy laws in the United States such as the CCPA in California, may
            give you rights over your personal information. We offer the following rights to all
            users, wherever they live:
          </p>
          <Bullets
            items={[
              "Access: most of your information is visible in the app when you are signed in, and you can ask us for the rest.",
              "Portability: you can request a copy of your information, as described in section " + n("your-choices") + ".",
              "Correction: you can edit your profile and content in the app.",
              "Deletion: you can delete your account yourself, from Settings.",
              "Email preferences: you can unsubscribe using the link in any email, or in Settings.",
              "Objection and complaints: you can contact us about how your information is used.",
            ]}
          />
          <p>
            We do not sell your personal information or share it for targeted advertising, so there
            is no sale or sharing to opt out of.
          </p>
          <p>
            We will not discriminate against you for exercising any of these rights.
          </p>
          <p className="font-medium text-slate-900">Automated decision-making</p>
          <p>
            We do not make decisions about you based solely on automated processing. Output from
            the AI features is a suggestion for you to review. It is not used to make decisions
            about you and is not added to any record about you.
          </p>
        </Section>

        <Section id="dnt" number={n("dnt")} title="Do Not Track signals">
          <p>
            Some browsers can send a &quot;Do Not Track&quot; signal. PursuitHQ does not track you
            across other websites and does not allow third parties to do so, so there is no
            cross-site tracking for the signal to turn off, and we treat every visitor the same
            way whether or not the signal is sent.
          </p>
        </Section>

        <Section id="international" number={n("international")} title="Where your information is processed">
          <p>
            PursuitHQ is operated from the United States, and your information is stored and
            processed in the United States and in other countries where our service providers
            operate. If you use PursuitHQ from outside the United States, your information will be
            transferred to the United States, where data protection laws may differ from those
            where you live. Where the law requires it, we rely on our service providers&apos;
            standard contractual clauses or other approved safeguards for these transfers.
          </p>
        </Section>

        <Section id="age" number={n("age")} title="Age requirement">
          <p>
            PursuitHQ is not intended for anyone under 16, and you must be at least 16 to create
            an account. We ask for your date of birth when you register, and accounts with a date
            of birth under 16 cannot be used. If we learn that an account belongs to someone under
            16, we will close it and delete the associated information.
          </p>
        </Section>

        <Section id="changes" number={n("changes")} title="Changes to this policy">
          <p>
            We may update this Privacy Policy as PursuitHQ changes. When we do, we will update the
            &quot;Last updated&quot; date at the top of this page. Please review it from time to
            time.
          </p>
        </Section>

        <Section id="contact" number={n("contact")} title="Contact us">
          <p>
            If you have questions about this policy, wish to make a request about your data, or
            believe something here does not match how PursuitHQ works, contact us at {mail}. To
            report a security concern, please include &quot;Security&quot; in the subject line.
          </p>
        </Section>
      </div>

      <p className="mt-6 text-sm text-slate-600">
        See also our{" "}
        <a href="/terms" className="font-medium text-indigo-600 hover:text-indigo-700">
          Terms of Service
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
