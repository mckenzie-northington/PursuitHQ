/*
  CONTACT ADDRESS: support@pursuit-hq.com below is a placeholder. Replace it
  with a real, monitored mailbox before anyone outside the project uses this
  app - a privacy policy that points at an address nobody reads is worse than
  no address at all. The same placeholder is in app/terms/page.js.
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
    "What PursuitHQ stores, who else it is sent to, and what you can change or delete.",
};

const LAST_UPDATED = "26 December 2026";

const SECTIONS = [
  { id: "who", title: "Who runs PursuitHQ" },
  { id: "you-give", title: "What you tell us" },
  { id: "you-make", title: "What the app stores as you use it" },
  { id: "ai", title: "AI features and Google - please read this one" },
  { id: "third-parties", title: "The other companies involved" },
  { id: "not-done", title: "What PursuitHQ does not do" },
  { id: "others-see", title: "What other students can see" },
  { id: "your-choices", title: "Your choices, and one honest gap" },
  { id: "security", title: "How your information is protected" },
  { id: "retention", title: "How long things are kept" },
  { id: "rights", title: "Your rights over your data" },
  { id: "age", title: "Age" },
  { id: "changes", title: "Changes to this page" },
  { id: "contact", title: "Contact" },
];

const card = "rounded-xl border border-slate-200 bg-white p-5";

/*
  The summary table - a "privacy nutrition label".

  It exists because almost nobody reads a privacy policy end to end, and the
  handful of facts that would actually change somebody's mind are scattered
  across twelve sections. Every row here is answered properly further down, and
  every row is a claim checked against the code rather than an aspiration. If a
  feature ever makes one of these false, this table is wrong and has to change
  in the same commit as the feature.
*/
const LABEL = [
  ["Data sold or shared for advertising", "Never. No arrangement exists and none is planned."],
  ["Advertising, tracking pixels, third-party embeds", "None anywhere in the app."],
  ["Analytics or session recording", "None. Nobody is watching how you use it."],
  ["Cookies", "No third-party or advertising cookies. Only your sign-in token and your light/dark choice, both kept in your browser."],
  ["Sent to an AI company", "Only what you put into an AI feature, and only to Google Gemini."],
  ["Used to train AI models", "No. PursuitHQ pays for Gemini so that your content is not used for training."],
  ["Visible to other students", "Nothing, unless you turn on discoverability - plus whatever you send people directly."],
  ["Your email address shown to others", "Never, including in student search."],
  ["Delete your account", "Yourself, from Settings, immediately and permanently."],
  ["Get a copy of your data", "By emailing support. There is no self-serve export yet."],
  ["Encrypted in transit", "Yes, everywhere."],
  ["Two-step verification", "Available, and worth turning on."],
  ["Payment details", "Handled by Stripe. PursuitHQ never sees or stores your card."],
  ["Minimum age", "16."],
];

function NutritionLabel() {
  return (
    <section aria-labelledby="at-a-glance" className={`mt-6 ${card}`}>
      <h2 id="at-a-glance" className="font-medium text-slate-900">
        At a glance
      </h2>
      <p className="mt-2 text-sm text-slate-600">
        The short version. Every line is explained properly below.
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

  return (
    <div className="mx-auto max-w-3xl px-6 py-10">
      <h1 className="font-serif text-3xl font-medium tracking-tight">Privacy Policy</h1>
      <p className="mt-1 text-sm text-slate-600">Last updated {LAST_UPDATED}</p>

      <section className={`mt-6 ${card}`}>
        <div className="space-y-3 text-sm leading-relaxed text-slate-700">
          <p>
            PursuitHQ is a student project, not a company. This page says what the
            app stores, who else ends up holding it, and what you can change or
            delete. It is written to be read rather than to sound impressive, so
            it is in plain English and it is short where it can be.
          </p>
          <p>
            One part matters more than the rest. If you use the AI features, what
            you send goes to Google. PursuitHQ pays for Gemini specifically so
            that your content is not used to train anything - but it still leaves
            this app and is briefly held by another company. That is{" "}
            <a href="#ai" className="font-medium text-indigo-600 hover:text-indigo-700">
              section {n("ai")}
            </a>
            . Read it before you paste a resume.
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
        <Section id="who" number={n("who")} title="Who runs PursuitHQ">
          <p>
            PursuitHQ is built and maintained by one college student. There is no
            company behind it, no staff, and no support desk. Where this page says
            &quot;we&quot;, it means that one person.
          </p>
          <p>
            This page covers the PursuitHQ website and the API behind it. It does
            not cover anything else you might link to from inside the app.
          </p>
        </Section>

        <Section id="you-give" number={n("you-give")} title="What you tell us">
          <p>To create an account, you give:</p>
          <Bullets
            items={[
              "Your first and last name.",
              "Your email address, which is also how you sign in.",
              "A password. It is stored only as a PBKDF2 hash, through ASP.NET Identity. The password you typed is never written down anywhere, so nobody - including whoever is running the app - can read it back.",
              "Your time zone, so that due dates and reminder times mean what you expect.",
              "Your date of birth, to check you are old enough to have an account and to tell you when buying Student Pro needs a parent or guardian's permission. It is never shown to anyone, including other students.",
              "The date the account was created.",
            ]}
          />
          <p>
            Everything on your profile beyond that is optional and starts empty:
            your school, your major, your graduation year, your education level
            (not set, high school, college, university, or other) and a profile
            photo. You can leave all of it blank and the app still works.
          </p>
          <p>
            If you buy Student Pro, you type your card into Stripe&apos;s checkout page, not into
            PursuitHQ. PursuitHQ keeps only what it needs to know which plan you have: your
            Stripe customer and subscription ids, the plan, its status and when it renews or
            ends, and which Semester Pass purchases you made. It never receives your card
            number.
          </p>
        </Section>

        <Section
          id="you-make"
          number={n("you-make")}
          title="What the app stores as you use it"
        >
          <p>
            PursuitHQ is a place to keep your own coursework and career material,
            so most of what it stores is simply what you put in it.
          </p>
          <p className="font-medium text-slate-900">Coursework</p>
          <Bullets
            items={[
              "Courses and class schedules.",
              "Assignments, including due dates and any grades you record.",
              "Calendar events and notes.",
              "Study materials you upload: PDF, Word, PowerPoint, Excel, plain text and images.",
            ]}
          />
          <p className="font-medium text-slate-900">Study tools</p>
          <Bullets
            items={[
              "Flashcard decks.",
              "Quizzes, and your attempts at them.",
              "Study guides.",
              "Study-chat conversations.",
              "Study sessions.",
            ]}
          />
          <p className="font-medium text-slate-900">Career</p>
          <Bullets
            items={[
              "Resumes, including anything you type into them.",
              "Goals, skills and certifications.",
              "Job postings you save.",
            ]}
          />
          <p className="font-medium text-slate-900">People</p>
          <Bullets
            items={[
              "Connection requests, and any note you attach to one.",
              "Direct messages and group messages.",
              "Reactions to messages, and any file you attach to a message.",
              "Group names, descriptions and photos.",
            ]}
          />
          <p className="font-medium text-slate-900">Two live signals</p>
          <p>
            Inside a conversation, the app shares how far you have read (read
            receipts) and whether you are typing right now. Other people in that
            conversation see both. There is no hidden way to read a message
            without the sender knowing.
          </p>
          <p className="font-medium text-slate-900">Settings</p>
          <p>Your notification preferences, which you can change at any time.</p>
        </Section>

        <Section
          id="ai"
          number={n("ai")}
          title="AI features and Google - please read this one"
        >
          <p>
            Four features send your content to Google&apos;s Gemini API: resume
            review, flashcard generation, quiz and study-guide generation, and
            study chat. Your data goes to Google through those features and no
            other part of the app.
          </p>

          <div className="rounded-md border border-indigo-200 bg-indigo-50 px-4 py-3 text-sm leading-relaxed text-indigo-900">
            <p className="font-medium">
              PursuitHQ pays for Gemini. On a paid plan, Google states that it
              does not use prompts or responses to improve its products or train
              its models.
            </p>
            <p className="mt-2">
              That is the whole reason PursuitHQ pays for it. On Google&apos;s
              free tier, submitted content <em>is</em> used to improve their
              products, and that was not an acceptable thing to do with somebody
              else&apos;s resume or coursework.
            </p>
            <p className="mt-2">
              Google does still record prompts and responses for a limited period,
              to detect abuse of its service and to meet legal obligations. So
              your content does leave PursuitHQ and is briefly held by Google - it
              is simply not used to build anything.
            </p>
          </div>

          <p className="font-medium text-slate-900">What that means in practice</p>
          <p>
            Less caution is needed than on a free plan, but not none. Your content
            still travels to another company, and once it has been sent it is out
            of PursuitHQ&apos;s hands - deleting it here does not pull it back.
          </p>
          <p>
            Treat the AI features the way you would treat any outside service.
            They are the right place for your own coursework and your own resume.
            They are not the place for an employer&apos;s internal documents, a
            professor&apos;s unpublished material, or anything covered by an
            agreement you signed.
          </p>
          <p>
            Skipping the AI features costs you nothing else. Courses, assignments,
            the calendar, messages and everything in section {n("you-make")} work
            without them.
          </p>
          <p className="font-medium text-slate-900">What is never sent</p>
          <p>
            A prompt contains only the data of the student who asked for it. No
            other student&apos;s work, messages, profile or files ever go into
            your prompt, and yours never go into theirs.
          </p>
        </Section>

        <Section
          id="third-parties"
          number={n("third-parties")}
          title="The other companies involved"
        >
          <p>
            Running a web app means other companies hold your data on the
            way through. These are all of them:
          </p>
          <Bullets
            items={[
              "Google (Gemini) - the AI features, as described in section " + n("ai") + ".",
              "Resend - sends the email the app sends you: assignment reminders, notifications about messages and connection requests, and password resets. Resend therefore handles your email address and the text of those emails.",
              "Neon - hosts the PostgreSQL database, which means almost everything in sections " + n("you-give") + " and " + n("you-make") + " sits on their servers.",
              "Cloudflare R2 - stores uploaded files: study materials, message attachments and profile photos.",
              "Vercel - hosts the website.",
              "Render - hosts the API.",
              "Stripe - takes payments for Student Pro, if you buy it. Stripe receives your name, your email address, your card and your billing address, and keeps the payment records the law requires it to keep. Through Stripe Managed Payments, Stripe is also the seller on record and handles sales tax.",
            ]}
          />
          <p>
            Each has its own privacy terms, and each is used as infrastructure:
            they store or move your data so the app can work. None of them is
            handed your data for their own advertising or marketing.
          </p>
        </Section>

        <Section
          id="not-done"
          number={n("not-done")}
          title="What PursuitHQ does not do"
        >
          <p>
            These are worth stating, because they are not what you would expect
            from most apps:
          </p>
          <Bullets
            items={[
              "There is no advertising anywhere in PursuitHQ.",
              "Your data is not sold, rented, or shared with anyone for marketing. There is no arrangement of that kind and no plan for one.",
              "There are no analytics, no tracking pixels, no third-party embeds and no advertising cookies. Nobody is following you around the web on PursuitHQ's behalf.",
              "There is no cookie banner, because there is nothing to consent to. The only things kept in your browser are the token that keeps you signed in and your choice of light or dark theme.",
              "Notification emails tell you who messaged you and which group it was in. They never quote the message. The content of what somebody sent you stays inside the app, where it is behind your password.",
              "Images you upload are re-encoded on the server. That strips EXIF metadata, including the GPS coordinates some phones quietly attach to photos.",
              "Uploaded files are never put in a public folder. Every download goes through an endpoint that checks who you are first, so knowing a file's address is not enough to open it.",
            ]}
          />
        </Section>

        <Section
          id="others-see"
          number={n("others-see")}
          title="What other students can see"
        >
          <p className="font-medium text-slate-900">
            You are not findable until you say so
          </p>
          <p>
            Being listed in the student directory is off by default. Until you
            turn on &quot;Let other students find me&quot; in Settings, searching
            for you turns up nothing. When you do turn it on, a classmate
            searching sees your name, your school and your year. Your email
            address is never shown.
          </p>
          <p className="font-medium text-slate-900">Inside a conversation</p>
          <p>
            The people in a conversation with you see your messages, anything you
            attach, your reactions, how far you have read, and when you are
            typing. Group members see the group name, description and photo.
          </p>
          <p className="font-medium text-slate-900">Connection requests</p>
          <p>
            A note attached to a connection request is shown to the person you
            sent it to.
          </p>
          <p className="font-medium text-slate-900">Blocking</p>
          <p>
            You can block another student. Use it; it is there for exactly the
            reason you think.
          </p>
        </Section>

        <Section
          id="your-choices"
          number={n("your-choices")}
          title="Your choices, and one honest gap"
        >
          <p className="font-medium text-slate-900">Delete your account</p>
          <p>
            Deleting your account removes your rows from the database and the
            files stored for you: study materials, message attachments and your
            profile photo. It is permanent, and there is no undo, so take a copy
            of anything you want to keep first.
          </p>
          <p>
            One exception, and it is worth being precise about. Messages you
            have already sent to other people are not removed from their
            conversations. They stop being connected to you - your name comes
            off them and they are shown as coming from a deleted account - but
            the text stays where it is. Deleting them outright would mean
            reaching into other people&rsquo;s conversations and taking messages
            out of the middle, leaving replies answering things that are no
            longer there. Any files you attached to those messages are deleted
            along with everything else.
          </p>
          <p className="font-medium text-slate-900">Change things in Settings</p>
          <Bullets
            items={[
              "What the app emails you about, or whether it emails you at all.",
              "Your time zone.",
              "Whether other students can find you.",
              "Your password, and two-step verification.",
            ]}
          />
          <p className="font-medium text-slate-900">Getting a copy of your data</p>
          <p>
            There is no export feature yet. That is a real gap rather than a
            position, and it is worth saying plainly instead of burying. Until it
            exists, email{" "}
            <a
              href="mailto:support@pursuit-hq.com"
              className="font-medium text-indigo-600 hover:text-indigo-700"
            >
              support@pursuit-hq.com
            </a>{" "}
            and the request will be put together by hand. One person does that by
            hand, so allow some days for it.
          </p>
        </Section>

        <Section
          id="security"
          number={n("security")}
          title="How your information is protected"
        >
          <Bullets
            items={[
              "Passwords are hashed with PBKDF2 through ASP.NET Identity and never stored in plain text.",
              "You can turn on two-step verification with an authenticator app, in Settings. If you do one thing from this list, do that one.",
              "Every database query is scoped to the signed-in student, so guessing at an id does not return somebody else's rows. Reading a conversation requires being an active member of it.",
              "Sign-in and registration are rate limited, which slows down anyone trying passwords in bulk. The AI features are rate limited too, per account.",
              "Anything you send to an AI feature is passed as data, inside markers generated fresh for each request, and kept out of the position where the instructions live. That is there so text in an uploaded file cannot issue orders to the model - including a resume written to flatter an automated reviewer, or a test answer written to mark itself correct.",
            ]}
          />
          <p className="font-medium text-slate-900">The honest part</p>
          <p>
            No system is perfectly secure, and it would be dishonest to write this
            section as though this one were. PursuitHQ is a student project
            maintained by one person. There is no security team, no audit and
            nobody on call at three in the morning.
          </p>
          <p>
            So: use a password you do not use anywhere else, turn on two-step
            verification, and do not keep anything here that would seriously hurt
            you if it got out.
          </p>
        </Section>

        <Section
          id="retention"
          number={n("retention")}
          title="How long things are kept"
        >
          <p>
            The honest shape of this: PursuitHQ keeps what you put in it for as
            long as your account exists, because all of it is there for you to
            use. A course from last semester is still useful; a resume from two
            years ago is still yours. Nothing is deleted on a timer behind your
            back.
          </p>
          <p>When that changes:</p>
          <Bullets
            items={[
              "Delete your account and your rows and files go immediately, not after a grace period. The one exception is messages already delivered to other people, explained in section " + n("your-choices") + ".",
              "Delete a single item - a course, a note, an uploaded file, a resume - and it goes immediately too.",
              "Notification records, which track that a reminder was sent so you are not emailed twice about the same deadline, are kept while your account exists. They record that an email went out and when, never what it said.",
              "A count of accounts created and deleted is kept permanently, with no name, no email and no account id attached - just a date and whether it was a creation or a deletion. It is there so the project can tell whether anyone is using it. It cannot be traced back to you because there is nothing in it to trace.",
            ]}
          />
          <p className="font-medium text-slate-900">
            What the other companies keep
          </p>
          <p>
            Deleting something here does not reach into the companies in section{" "}
            {n("third-parties")}. Database backups at Neon, email delivery logs
            at Resend, payment records at Stripe and abuse-detection logs at Google each have their own
            retention, set by them and not by PursuitHQ. In practice that means a
            deleted item can persist in somebody&apos;s backup for a while after
            it is gone from here. That is true of essentially every web app, and
            it is better said than left implied.
          </p>
        </Section>

        <Section
          id="rights"
          number={n("rights")}
          title="Your rights over your data"
        >
          <p>
            Depending on where you live, the law may give you specific rights
            over your personal data - most commonly under the GDPR in the UK and
            EU, or under state privacy laws in the US such as the CCPA in
            California. Rather than work out which applies to you, PursuitHQ
            offers the same things to everybody:
          </p>
          <Bullets
            items={[
              "See what is held about you. Most of it is already on screen when you are signed in; for the rest, ask.",
              "Get a copy of it, in a form you can take elsewhere. By email request for now, as section " + n("your-choices") + " says.",
              "Correct it. Your profile and everything you created is editable in the app.",
              "Delete it. From Settings, yourself, without asking anybody.",
              "Stop the email. One click from the bottom of any email, or in Settings.",
              "Object or complain. Email and say so.",
            ]}
          />
          <p>
            There is nothing to opt out of on the two that usually matter most:
            your data is never sold, and it is never used for targeted
            advertising, so there is no sale or sharing to withdraw from.
          </p>
          <p>
            You will not be treated differently for exercising any of this.
            There is no paid tier to lose and no feature switched off as a
            consequence.
          </p>
          <p className="font-medium text-slate-900">Automated decisions</p>
          <p>
            Nothing here makes a decision about you automatically. The AI
            features produce suggestions you read and judge - a resume review is
            an opinion, not an assessment that goes anywhere or is kept on a
            record about you.
          </p>
        </Section>

        <Section id="age" number={n("age")} title="Age">
          <p>
            You have to be at least 16 to have a PursuitHQ account. Sign-up asks
            for your date of birth, and an account whose date of birth is under
            16 cannot be used. If an account turns out to belong to somebody
            younger, it will be removed along with the data attached to it.
          </p>
        </Section>

        <Section id="changes" number={n("changes")} title="Changes to this page">
          <p>
            PursuitHQ is still being built, and what it collects will change as
            features are added. When that happens, this page is updated in the
            same breath and the date at the top changes with it. It is worth a
            look now and then.
          </p>
        </Section>

        <Section id="contact" number={n("contact")} title="Contact">
          <p>
            Questions about any of this, a request for your data, or something on
            this page that does not match what you see the app doing:{" "}
            <a
              href="mailto:support@pursuit-hq.com"
              className="font-medium text-indigo-600 hover:text-indigo-700"
            >
              support@pursuit-hq.com
            </a>
            . If you have found something that looks like a security problem,
            please say so in the subject line.
          </p>
        </Section>
      </div>

      <p className="mt-6 text-sm text-slate-600">
        See also the{" "}
        <a href="/terms" className="font-medium text-indigo-600 hover:text-indigo-700">
          Terms of Service
        </a>
        .
      </p>
    </div>
  );
}
