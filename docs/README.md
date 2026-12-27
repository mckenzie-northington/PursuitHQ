# PursuitHQ Documentation

The full plan for PursuitHQ — what it does, how it's built, and what it takes to run it for real users.

## Read in this order

| Document | What's in it |
|---|---|
| [START-HERE.md](START-HERE.md) | **Read this first when picking the project back up** — how to start everything, what works, what's next, and fixes for problems already hit |
| [Requirements.md](Requirements.md) | Purpose, target users, scope, user stories, functional and non-functional requirements, success criteria |
| [Features.md](Features.md) | Every feature in detail: behavior, acceptance criteria, entities involved, and which release it lands in |
| [DatabaseDesign.md](DatabaseDesign.md) | Every entity with its fields, the UML class diagram, the DbContext, and the build order |
| [ApiDesign.md](ApiDesign.md) | Every REST endpoint, conventions, status codes, error shape, what is and is not paginated |
| [Architecture.md](Architecture.md) | System diagram, backend layers, project structure, file storage design, AI service design, frontend routes, configuration |
| [Security.md](Security.md) | Authentication, data isolation, upload security, secrets, privacy, pre-launch checklist |
| [Deployment.md](Deployment.md) | Hosting, environment variables, migrations, CI/CD, local setup, monitoring, launch checklist |
| [Roadmap.md](Roadmap.md) | Phased build plan from setup through deployment, with a definition of done |

## Quick summary

PursuitHQ is a student success platform: courses and a calendar covering classes, assignments, reminders and other activities, per-course study materials (files, folders, and typed notes), AI study tools that turn those materials into flashcards, practice tests and study guides plus a per-course tutor you can ask questions, email reminders for deadlines and schedules, a resume builder with AI review and a resume-to-posting matcher, and — built in September 2026 — a student directory, connections, and direct and group messaging with reactions, attachments, search, typing indicators and read receipts.

Goals, skills and certifications are entities and tables with no code on top of them yet; that is Phase 8, and the largest missing feature.

**Stack:** ASP.NET Core Web API on .NET 10 · Entity Framework Core · PostgreSQL · Next.js 16 · Tailwind CSS 4

**Plans and billing:** free, or Student Pro ($9 a month, or a $29 Semester Pass for 120 days) through Stripe. See `Billing.md` and `Freemium.md`.

**Tests:** `Backend/PursuitHQ/PursuitHQ.Tests` (xUnit on SQLite) holds 190 tests: conversation isolation, email verification, plan entitlements and AI limits, the Stripe webhook and checkout, the age check, syllabus import and profile photo decoding. Run them with `dotnet test PursuitHQ.Tests` from `Backend/PursuitHQ`. Pages and layouts are still checked by hand.

## Open decisions

These are recorded so they don't get lost. Update this list as they're settled.

1. ~~**AI provider**~~ — **Decided: Google Gemini** (`gemini-3.8-flash`), behind an `IAiService` interface. **Billing is enabled**, which both lifted the free tier's 20-requests-per-minute ceiling and changed the data terms; cost is roughly a penny per request. See `Architecture.md` §5d and `START-HERE.md` §5a. ~~**Open sub-item:** check whether the paid tier still trains on submitted content~~ — **answered, 22 September 2026:** it does not. Google's Gemini API Additional Terms state that on paid services it does not use prompts or responses to improve its products; it does still log them briefly for abuse detection and legal compliance. The privacy policy says both.
2. ~~**Job-board API**~~ — **Closed: no longer needed.** Job search and the application tracker were built and then removed in September 2026. Adzuna's listings were reliably stale — postings had closed by the time you clicked through — and maintaining a job feed was taking time from the study features. `Roadmap.md` §5 records what was deleted and what was deliberately kept so it can return: the resume matcher and saved jobs both survived.
3. ~~**Time zones**~~ — **Settled and built.** Stored `DateTime` values are wall-clock times, not instants: a 9 AM class is 9 AM, and nothing is converted in either direction. What makes that safe off one laptop is `ApplicationUser.TimeZone` — an IANA zone set at registration, changeable in settings, and turned into the student's local "now" by `IUserClock`. Every "is this overdue" and every reminder is asked against *their* wall clock, not the server's. An unrecognised zone id falls back to server time with a warning rather than throwing, because Windows and Linux do not agree on every name.
4. ~~**Account recovery**~~ — **Built, including the email.** Request a link, set a new password, lockout cleared on success; tokens expire after an hour and work once. The link is emailed through Resend; with no API key configured `ConsoleEmailService` prints it to the API terminal instead, and in Development it also comes back on the response so a reset can be tested without a mailbox. Related decision: `forgot-password` reveals whether an account exists **only** in Development, because in production that would let anyone enumerate who has signed up.
5. **Email sending domain** — Resend's free tier covers the volume; a custom sending domain needs DNS records on a domain you control.
6. **Cold starts** — accept Render free's ~1 minute wake-up, keep the instance warm with the reminder cron, or pay ~$7/month once real users are on it.
7. **Dark mode is palette remapping, not per-element theming.** One CSS file rewrites the app's small colour palette when `.dark` is set, rather than a `dark:` variant on every class in fourteen files. It holds as long as `bg-white` always means "a surface". The first page that needs something to stay white in dark mode is the signal to revisit this. See the note at the top of `globals.css`.
8. **Messaging polls; it does not push.** Four timers — the conversation list every 15 seconds, the open thread every 5, typing and read receipts every 2.5, and the unread badge in `useUnread` — stand in for a real-time connection, because polling is a `setInterval` and SignalR is a hub, a client library, a connection lifecycle and a deployment concern. Every badge already reads from `useUnread`, so swapping in SignalR later touches a handful of files rather than every component that shows a number. Revisit when the request volume starts to matter or a five-second delay starts to feel wrong.
9. **File storage has two implementations behind one interface.** `LocalFileStorageService` for development, `S3FileStorageService` (Cloudflare R2) for production, chosen by `FileStorage:Provider`. It falls back to local disk when an S3 credential is missing rather than refusing to start, because a half-configured bucket should degrade to something that works while you fix it — the startup log names which was chosen, since silently writing to the wrong place is the bad outcome. Stored keys match between the two, so switching moves bytes rather than rows.

## Keeping these current

If the design changes, update the doc before or alongside the code. These files are the reference another developer reads to understand the project — stale docs are worse than no docs.

These files drifted badly once already: the roadmap still showed the job tracker as finished and the calendar as not started, weeks after the opposite was true. Updating a doc in the same sitting as the code costs a few minutes; reconstructing what happened later costs much more.
