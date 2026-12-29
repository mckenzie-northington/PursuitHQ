# PursuitHQ — Freemium Plan

Status: **Phase 0 (audit) complete, 26 December 2026.** No code has changed yet.
Every later phase reads this file first and updates it at the end.

---

## 1. Decisions so far

Updated 26 December 2026 after the Phase 0 review. These replace the limits
first proposed in §6.

| Topic | Decision |
|---|---|
| Plans | Free $0. Student Pro **$9/month**, or **$29 once** for a 120-day Semester Pass. Both **plus tax** |
| Always free | Courses, calendar, assignments, group chats |
| Auth | Keep the custom JWT + 2FA. No third-party auth provider |
| Free AI | **One-time starter credits per account** (never reset), except syllabus imports (monthly) |
| Pro AI | A full set per period paid for: every 30 days on a Semester Pass, at each renewal on monthly. No reset job |
| Free-tier budget cap | All free users together may spend at most `Plans:FreeMonthlyBudgetUsd` (default **$15**) of AI per UTC month. After that, free AI pauses until the 1st with an upgrade message. Pro is never affected |
| Email verification | **Required before any AI credit works.** One starter pack per verified email |
| Billing/usage timestamps | UTC, names end in `Utc`, commented why |
| Model | `gemini-3.5-flash-lite`, minimal thinking, set per feature in config (§5) |
| Sales tax | Stripe Managed Payments (Stripe is merchant of record) if the account is eligible, else Stripe Tax with automatic tax. Prices are tax-exclusive. Never calculate tax ourselves |
| Income tax | Owner's responsibility: CPA check, separate bank account, set aside ~30% of profit (Phase 5 checklist) |

### Limits

| Feature | Free (once per account) | Pro (monthly) |
|---|---|---|
| AI study messages | 10 total | 300 |
| Study tools (flashcard decks + practice tests, shared) | 2 total | 50 |
| Homework problems (all hints + the solution) | 3 total | 75 |
| Resume AI (upload/parse + review, shared) | 1 total | 15 |
| Resume-to-job matches | 1 total | 20 |
| Syllabus imports | 2 total | 10 |

- Grading a test's written answers is included in that test's credit, with at
  most **2** graded submissions per test.
- Each limit has a period in config, `Lifetime` or `Monthly`, per plan.
- Pro credits refill by what was paid for, not on the 1st: every 30 days for a
  Semester Pass (120 days, so four sets) and at each renewal for monthly.
- Pages say "10 total", not "10 to start", so nobody expects a monthly refill.
- Existing users get a fresh starter pack when this ships.
- An expired Semester Pass counts as Free. Starter credits already used stay
  used.

Cost ceiling:
- A free account can cost at most about **$0.21 once** in normal use, and nothing
  after that. A very long syllabus can cost up to about $0.22 by itself.
- All free users together are capped at $15 a month.
- A Pro user who maxes every limit costs about **$3.60 a month plus homework**
  (study chat ~$1.76, study tools ~$1.32, resume ~$0.15, matches ~$0.16,
  syllabus ~$0.18). 75 homework problems, all very hard, add about $3.10, so
  about **$6.70** in all. Everyday problems cost about 1.5-2c each.
- Stripe takes 2.9% + $0.30, plus 3.5% for Managed Payments, plus 0.7% on
  subscriptions, on the total including tax. $9 leaves ~$8.00 a month and a $29
  pass ~$26.70, or ~$6.70 per 30 days.
- Homework help runs on `gemini-4-hydrogen` at low thinking, because a wrong
  solution costs more trust than it saves. Tested 27 Dec 2026 on 27 hard
  upper-year problems in engineering, math, physics, chemistry, biology,
  computing, statistics, economics and finance, each answered twice and checked
  against separately computed answers. Costs are at January 2027 prices:

  | Model, thinking | Clearly wrong, of 54 | Average cost |
  |---|---|---|
  | gemini-3.8-flash, low (used before) | 6 | 2.7c |
  | gemini-4-hydrogen, low (**used now**) | 1 | 4.1c |
  | gemini-4-hydrogen, medium | 0 | 7.3c |

  On 28 Dec 2026 `gemini-4-hydrogen` at low also got six everyday problems and
  two computer-made photos (a printed beam diagram, a handwritten circuit) all
  right, at 1.4-3.2c each.

### Email verification (Phase 1)

Nothing in the app confirms email addresses today: there is no
`GenerateEmailConfirmationTokenAsync` and no confirm endpoint, so every
existing account has `EmailConfirmed = false`. The email address can't be
changed after sign-up, so a verified address stays verified.

- **Login is not blocked.** Only AI credits require a verified email.
  Unverified users see a banner and a "Resend email" button.
- Send the email on sign-up, through the existing `EmailQueue` and
  `AccountNotifier`, with Identity's email confirmation token.
- The link carries the user id and token, **not the email address**. It goes
  to a frontend page that POSTs to `POST /api/auth/confirm-email`.
- Tokens are single-use and use Identity's existing token lifetime.
- `POST /api/auth/resend-confirmation` is authenticated, rate limited (the
  `auth` policy plus about 3 per hour per user), and says nothing about other
  accounts.
- A completed password reset also proves ownership, so it sets
  `EmailConfirmed = true`.
- Existing users: no email blast. They see the banner the next time they open
  an AI feature.
- Tests:
  - an unverified user gets the "verify your email" error and no credit is
    used;
  - confirming works once;
  - a bad or reused token fails;
  - resend is rate limited;
  - one user can't confirm another's account.

---

## 2. Repository state at audit time

| Check | Result |
|---|---|
| Branch | `feat/freemium-phase-0`, from `main` at `be15400` (pushed, clean) |
| Backend build | **API builds** (4 nullable warnings in `TextExtractionService.cs`) |
| Tests | **Test project does not compile.** `TestDb.NoStorage` does not implement `IFileStorageService.CheckAsync`, added in `a2c89ba` (storage health check). No tests can run until fixed |
| Pending model changes | None. `dotnet ef migrations has-pending-model-changes`: "No changes have been made to the model since the last migration" |
| Migrations | `AddTourFlag` and `AddAccountEvents` are committed. Notes saying otherwise are out of date |
| Frontend lint | **43 problems (40 errors, 3 warnings), all pre-existing.** 37 are `react-hooks/set-state-in-effect`, spread across 29 files |
| Tracked junk | `Backend/PursuitHQ/PursuitHQ.API/ef-error.log` is committed. No secrets in it, but it should be untracked and ignored |
| Repo visibility | **Public** (per `.gitignore`). Billing code is fine in public; keys must never be committed |

Fixing the test compile error is the first commit of Phase 1. The lint errors
stay as they are: Phase 1 will add no new ones, and fixing the existing 40 is a
separate task.

---

## 3. How the app works today (relevant parts)

**Auth.** ASP.NET Core Identity + JWT (60 min, stored in `localStorage`).
`ApiControllerBase` is `[Authorize]` and exposes `CurrentUserId`. 2FA issues a
5-minute pending token with audience `PursuitHQ2FA`; normal endpoints validate
`PursuitHQClient` only (`Program.cs` around line 82). Minimum age 16, stored as
`DateOfBirth`. `DELETE /api/auth/me` deletes an account (`AuthController.cs:482`).

**User model.** `ApplicationUser : IdentityUser` with profile fields, `TimeZone`,
`DateOfBirth`, `TermsAcceptedAt`, `HasSeenTour`, `CreatedAt` (UTC). No plan or
billing fields.

**Calendar.** `CalendarFeedService` merges class schedules, assignments, events
and reminders into one feed. **Assignments already show on the calendar
directly**, so a syllabus import should create `Assignment` rows and no
`CalendarEvent` rows. `Assignment` has `Title`, `Description`, `DueDate`
(DateTime, wall-clock), `Status`, `Grade`. It has **no type field and no "no
due time" flag**. `Course` has a free-text `Semester` and optional
`StartDate`/`EndDate` (`DateOnly`).

**Group chat.** `Conversation` + `ConversationMember` (Invited/Active/Left,
roles Member/Admin/Owner). Admin or Owner can invite; only Owner changes roles.
`MaxGroupMembers = 100` (`ConversationsController.cs:29`). Every endpoint goes
through `MemberAsync`, which returns the same 404 for not-found, never-member,
invited-only and left. **Inviting requires a connection.** An invite link
would skip that check (question Q5).

**Resume builder.** Upload → extract text → `ParseAsync` → editable resume;
`ReviewAsync` for content feedback; `MatchAsync` scores a resume against a job
posting (pasted text or an uploaded file; there is no link input).
**The posting is read before any credit is used**, so a posting that is too
short or a file that cannot be read costs nothing.

**Polling.** No SignalR. Messages every 5s, presence every 2.5s, conversation
list every 15s, unread dot every 30s. **All loops already pause on hidden
tabs** (`visibilityState`, 5 places). An open conversation also slows to
one check every 30 seconds after a minute without activity.

**Rate limiting** (`Program.cs`; all but the global one counted in the database):
- Global: 300/min per user or IP.
- `auth`: 20 per 15 min per IP.
- `ai`: 8 per 5 min per user.

**AI limiter.** `AiUsageLimiter`: in memory, **5 requests per day shared
across all AI features**, keyed by server-local date. Problems:
- `Peek` then `Consume` is not atomic, so parallel requests can go past the
  limit.
- The credit is used *before* the Gemini call and never refunded on failure.
- A restart clears the counts.

Phase 1 replaces it.

---

## 4. Every Gemini call

All calls go through `GeminiAiService.SendAsync` → `POST
v1beta/interactions`.

**No call sets `generation_config` today: there is no output cap and no
thinking setting, and token usage is not read or logged.**

Retries: 2 retries on 5xx; 429 is not retried.

| # | Endpoint | Service method | Feature (credit) | Model setting | Input cap | Output cap | Current limit |
|---|---|---|---|---|---|---|---|
| 1 | `POST /api/study/conversations/{id}/ask` | `StudyChatService.AskAsync` | AI study messages | `StudyToolModel` | Source 30,000 chars + last 10 turns (no per-turn cap) + question 4,000 chars | none | daily cap + `ai` |
| 2 | `POST /api/flashcarddecks/generate` | `StudyToolAiService.GenerateFlashcardsAsync` | Study tools | `StudyToolModel` | 40,000 chars | none | daily cap + `ai` |
| 3 | `POST /api/quizzes/generate` | `StudyToolAiService.GenerateTestAsync` | Study tools | `StudyToolModel` | 40,000 chars | none | daily cap + `ai` |
| 4 | `POST /api/quizzes/{id}/attempts` | `StudyToolAiService.GradeWrittenAnswersAsync` | Included in test (max 3 graded submissions) | `StudyToolModel` | Written answers + key | none | daily cap + `ai` (only if written answers exist) |
| 5 | `POST /api/resumes/import` | `ResumeAiService.ParseAsync` | Resume AI | `ResumeModel` | 20,000 chars | none | daily cap + `ai` |
| 6 | `POST /api/resumes/{id}/review` | `ResumeAiService.ReviewAsync` | Resume AI | `ResumeModel` | Resume JSON | none | daily cap + `ai`; falls back to rule-based review at the limit |
| 7 | `POST /api/resumes/{id}/match` | `ResumeAiService.MatchAsync` | Resume-to-job matches | `ResumeModel` | Resume + posting 15,000 chars | none | daily cap + `ai` |
| — | none | `GeminiAiService.CompleteWithSearchAsync` | **Unused**: no callers | `SearchModel` | — | — | — |

Nothing else calls Gemini. All three model settings are `gemini-3.8-flash`.

**Study chat can also produce a study guide or a practice test** (wrapped in
per-request `PromptFence` markers). An 800-token cap would cut those off. See
Q2.

---

## 5. Models, thinking and output caps (checked 26 Dec 2026)

| | gemini-3.5-flash-lite | gemini-3.8-flash |
|---|---|---|
| Input / 1M tokens | $0.30 | $0.75 now, **$1.50 from 1 Jan 2027** |
| Output / 1M (includes thinking) | $2.50 | $3.75 now, **$7.50 from 1 Jan 2027** |
| Thinking levels | minimal (default), low, medium, high | low, medium (default), high. **minimal returns an error** |
| Structured output | Yes (`response_format` with `mime_type` + `schema`) | Yes |
| Context / max output | 1,048,576 / 65,536 | 1,048,576 / 65,536 |

Key facts for Phase 1:
- `max_output_tokens` **includes thinking tokens**. If the cap is reached, the
  interaction ends with status `"incomplete"` and the output may be truncated
  or **empty**, and the thinking is still billed. So:
  - set `generation_config.thinking_level` explicitly;
  - leave headroom above the visible-text cap;
  - treat `"incomplete"` or empty output as a failure and refund the credit.
- Usage is reported at `usage.total_input_tokens`, `total_output_tokens`,
  `total_thought_tokens`. Phase 1 should log these per feature, so this
  section's estimates can be replaced with real numbers.
- Schema `minLength`/`maxLength` are stripped, not enforced. The server must
  still validate everything (it already does for study tools and resumes).

**Recommendation:** `gemini-3.5-flash-lite` with `thinking_level: minimal` for
every feature, set per feature in config. After 1 January, 3.8 Flash costs
5× more for input and 3× more for output, and it cannot turn thinking down to
minimal. Keep 3.8 Flash as an option for resume review if quality drops
noticeably.

Proposed caps (visible output + thinking headroom, all in config):

| Feature | `max_output_tokens` | Input cap |
|---|---|---|
| Study chat (plain answer) | 800 + 400 headroom | Source 20,000 chars (down from 30,000); history 10 turns, each turn cut to 2,000 chars |
| Study chat producing a guide/test | see Q2 | same |
| Flashcards | 4,000 | 40,000 chars |
| Practice test | 5,000 | 40,000 chars |
| Grading | 2,000 | answers capped by existing DTOs |
| Resume parse | 4,000 | 20,000 chars |
| Resume review | 2,500 | resume JSON |
| Job match | 2,000 | resume + 15,000 chars |
| Syllabus import (Phase 2) | 8,000 per part | 120,000 chars, read in parts of 25,000; a part whose answer is cut off is split and re-read; at most 10 calls per import |

---

## 6. Worst-case cost per Pro user per month (original estimate; superseded by §1)

These are estimates: about 4 characters per token, full input every time,
output at the cap, gemini-3.5-flash-lite with minimal thinking. Real figures
come from the usage logging in Phase 1.

| Feature | Per call (in / out tokens) | Cost per call | Pro limit | Worst case |
|---|---|---|---|---|
| Study chat (30k source, as today) | ~12k / 1.2k | ~$0.0066 | 300 | ~$1.98 |
| Study chat (20k source, proposed) | ~9.5k / 1.2k | ~$0.0059 | 300 | ~$1.76 |
| Study tools + 3 gradings | ~11k / 4–5k + 3 × (3k / 2k) | ~$0.032 | 100 | ~$3.20 |
| Resume AI | ~5k / 3–4k | ~$0.010 | 30 | ~$0.30 |
| Job match | ~9k / 2k | ~$0.008 | 40 | ~$0.31 |
| Syllabus import | ~10k / 6k | ~$0.018 | 20 | ~$0.36 |
| **Total (proposed caps)** | | | | **~$5.90** |

The same usage on gemini-3.8-flash at 2027 prices is roughly **$20 or more**.

Revenue per Pro user per month, after Stripe's ~2.9% + $0.30:
- Monthly: $9 → ~$8.30.
- Semester Pass: $29 → ~$27.70 over 4 months → **~$6.90/month**.

**$5.90 is over the $1.50 target.** It's a ceiling nobody realistically
reaches (it means maxing out every feature), but study tools are the main
cost. To bring the worst case down:

| Change | Saves |
|---|---|
| Study tools Pro 100 → **50** | ~$1.60 |
| Graded submissions per test 3 → **2** (at 50 tests) | ~$0.30 |

Result: worst case **about $4.00**, with a typical user at an estimated 10–25%
of that. Getting under $1.50 would need Pro chat around 150, which is low for
a paid plan. Decision for you: Q1.

Fixed monthly costs that start when you charge money: see §9.

---

## 7. Files per phase

**Phase 1 — plans and AI usage limits**
- New:
  - email verification: `POST /api/auth/confirm-email`,
    `POST /api/auth/resend-confirmation`, a confirmation email in
    `AccountNotifier`/`EmailComposer`, frontend `app/verify-email/page.js` and
    a banner component
  - `Models/AiUsage.cs` (UserId, Feature, PeriodStartUtc, Used; unique on all
    three)
  - `Models/PlanTier.cs`, `SubscriptionStatus` enums
  - `Services/PlanOptions.cs` (limits, models, caps)
  - `Services/IEntitlementService.cs`, `Services/EntitlementService.cs`
    (plan, limits, atomic reserve/refund)
  - `Services/AiFeature.cs`
  - `Controllers/UsageController.cs` (`GET /api/usage`)
  - migration `AddPlansAndAiUsage`
  - frontend: `components/UsageBadge.js`, `components/UpgradeModal.js`,
    `lib/useUsage.js`
- Changed:
  - `ApplicationUser.cs` (5 billing fields)
  - `ApplicationDbContext`
  - `GeminiAiService.cs` (`generation_config`, `thinking_level`, status
    `incomplete`, read usage)
  - `IAiService.cs` (per-call options; return usage)
  - `AiOptions.cs`
  - `StudyChatService.cs` (history cap)
  - `StudyToolAiService.cs`, `ResumeAiService.cs`
  - controllers: `StudyController`, `FlashcardDecksController`,
    `QuizzesController` (grading count), `ResumesController`
  - `Program.cs`, `appsettings.json` (new `Plans` section)
  - `Quiz` or `QuizAttempt` (graded-submission count)
  - frontend: `study`, `flashcards`, `tests`, `resume/[id]`, settings
- Removed: `AiUsageLimiter.cs`, `IAiUsageLimiter.cs`, and
  `CompleteWithSearchAsync` (if you agree, Q4)
- Tests:
  - fix `TestDb`
  - new `EntitlementTests.cs`
  - a test that fails if a controller calls an AI service without the
    entitlement service

**Phase 2 — syllabus import**
- New:
  - `Services/SyllabusAiService.cs`
  - `Controllers/SyllabusController.cs` (extract → preview, confirm →
    transaction)
  - DTOs
  - frontend `app/courses/[id]/import/page.js`
- Changed: `Assignment` (type, and a no-time flag if you agree, Q6) plus a
  migration; the course page (entry point)
- Reused: `TextExtractionService`, upload validation, `PromptFence`
- Tests: `SyllabusImportTests.cs`
- **As built:**
  - `POST api/courses/{id}/syllabus/extract` (a course material id, or pasted
    text) returns rows to review and saves nothing. `.../confirm` saves the kept
    rows in one transaction.
  - A new upload goes through the normal Materials upload (same checks and
    storage), so the syllabus is also kept with the course's files.
  - The model returns month, day and year separately (0 when not stated).
    The server works out a missing year from the course's start/end dates, then
    from a year in the semester name, and otherwise leaves the date for the
    student. Nothing is invented.
  - Gemini structured output: `AiPrompt.ResponseSchema`, sent as top-level
    `response_format`. The server still validates every field.
  - Q6 accepted: `Assignment.Type` and `Assignment.HasDueTime`. A date-only
    item is stored at 23:59 that day and shown without a time on the
    calendar, dashboard and reminder emails. Existing rows keep
    `HasDueTime = true`.
  - Imports are Assignment rows, so the calendar shows them; no CalendarEvent
    rows are created. One "created" email per import, not one per row.
  - Schedule filter (no AI): only lines with dates or deadline words, plus two
    lines of context each side, are sent. It falls back to the whole syllabus
    when it finds fewer than 3 dated lines or would keep 80% or more. The
    review page says when it was used, with "Read the whole syllabus" (one
    more import). Up to 400,000 characters are taken from a file before the
    filter, and up to 120,000 are sent.
  - Long syllabi: read in parts (see §5). Cost per import is about $0.01-0.03
    for a normal syllabus (1-2 parts) and at most about $0.22 (10 calls at
    the cap). The worst case for a Pro user doing all 20 imports that way is
    about $4.40 a month; realistic use is well under $1. All of it is counted
    against the free-tier budget when the user is free.

**Phase 3 — group invite links**
- New:
  - `Models/GroupInvite.cs` (stores only a token hash, `ExpiresAtUtc`,
    `RevokedAtUtc`, `CreatedByUserId`)
  - migration
  - `Controllers/InvitesController.cs` (anonymous preview, authenticated
    join)
  - rate-limit policy `invite`
  - frontend `app/invite/[token]/page.js`
  - return-to-invite after login/register
- Changed: `ConversationsController` (create/list/revoke), `GroupSettings.js`,
  login/register pages, `AuthProvider.js`
- Tests: extend `ConversationIsolationTests.cs`
- As built:
  - `GroupInvites` table (additive migration `AddGroupInvites`). The token is
    32 random bytes, URL-safe; only its SHA-256 is stored, so a link is shown
    once and can't be fetched again.
  - Admins/owner make (1, 7 or 30 days), list and turn off links from group
    settings; at most 5 working links per group. Members and outsiders get 404.
  - `GET api/invites/{token}` is anonymous and shows only the name,
    description, head count and expiry. `POST api/invites/{token}/join` adds
    the caller as a plain member (or brings back somebody who left), posts a
    "joined with an invite link" system message, and is idempotent.
  - Refused: expired, turned-off or unknown links (all the same 404), a full
    group (100), and anybody with a block either way with a current member.
  - Rate limit `invite`: 30 requests per 10 minutes per IP.
  - `/invite/[token]` is public. Signed-out visitors go to sign up or sign in
    and come back to the invite (sessionStorage, `/invite/` paths only).
  - Joining by link needs no connection, and does not need a verified email.

**Phase 4 — Stripe (test mode)**
- Package: `Stripe.net` (latest; pin the API version it ships with)
- New:
  - `Services/BillingOptions.cs`, `Services/BillingService.cs`
  - `Controllers/BillingController.cs` (checkout, portal, status)
  - `Controllers/StripeWebhookController.cs`
  - `Models/ProcessedStripeEvent.cs`
  - migration
  - frontend `app/pricing/page.js`, `app/billing/success/page.js`, Manage
    Billing in settings
- Changed: `Program.cs` (flag, startup validation, webhook exempt from rate
  limiting), `AuthController` (cancel the subscription before deleting an
  account), `UpgradeModal.js`
- Tests: `StripeWebhookTests.cs`
- As built: see [Billing.md](Billing.md) for setup and testing.
  - Stripe.net 53.3.0, pinned to API version `2026-12-16.endive`.
  - Additive migration `AddStripeBilling`: `AspNetUsers.PlanCancelAtPeriodEnd`
    (default false), table `ProcessedStripeEvents`, index on
    `AspNetUsers.StripeCustomerId`.
  - Off by default (`Billing:Enabled=false`): pricing shows "coming soon",
    billing endpoints return 503, the webhook returns 404.
  - Webhook events are verified, then used only for ids: every object is
    fetched fresh from Stripe. Each event is handled once
    (`ProcessedStripeEvents`); a Semester Pass checkout is granted once even
    when both the webhook and the success page bring it.
  - Checkout needs a verified email, refuses paying twice for the same time,
    and lets a second Semester Pass add 120 days to the first.
  - Account deletion cancels a running subscription first, and stops if that
    fails.
  - A fully refunded Semester Pass ends by itself (`charge.refunded`): the
    days that purchase added come off, tracked in `SemesterPassPurchases`
    (additive migration `AddSemesterPassPurchases`). Partial refunds change
    nothing. A full refund of a subscription's latest payment cancels the
    subscription at once; refunding an older month does not.

**Phase 5 — launch readiness**
- `app/messages/page.js`, `lib/useUnread.js` (idle back-off)
- `app/terms/page.js`, `app/privacy/page.js` (drafts, marked for review)
- `docs/Deployment.md`, `docs/Security.md`, `docs/Architecture.md`
- New `docs/GoLive.md`

---

## 8. Packages and environment variables

| Phase | Package | Env vars (Render) |
|---|---|---|
| 1 | none. The Postgres race test runs only when `PURSUITHQ_TEST_POSTGRES` points at a disposable **local** database; otherwise SQLite covers it | none new. Limits live in `appsettings.json` → `Plans`; overridable as `Plans__...` (e.g. `Plans__FreeMonthlyBudgetUsd`, `Plans__Limits__StudyChat__ProLimit`, `Plans__Calls__StudyChat__Model`). **Remove from Render:** `Ai__RequestsPerUserPerDay`, `Ai__SearchModel`, `Ai__StudyToolModel`, `Ai__ResumeModel` — no longer read |
| 2 | none | none |
| 3 | none | none |
| 4 | `Stripe.net` | `STRIPE_SECRET_KEY`, `STRIPE_WEBHOOK_SECRET`, `STRIPE_MONTHLY_PRICE_ID`, `STRIPE_SEMESTER_PRICE_ID`, `Billing__Enabled` (default false), `Billing__AllowLiveKeys` (default false) |
| 5 | none | none |

Secrets go in `dotnet user-secrets` locally and Render env vars in
production, never in the repo.

---

## 9. Risks

1. **Vercel Hobby is non-commercial only.** Charging money means moving to
   Vercel Pro (~$20/month) before launch.
2. **Render free sleeps after 15 minutes.** Stripe retries webhooks, so nothing
   is lost, but the first event after an idle period waits about a minute, and
   checkout success can look delayed. Render Starter (~$7/month) fixes this.
   Fixed costs of about $27/month mean **about 5 paying users to break even**.
3. **Neon free and polling** (`Deployment.md` §2a). One open tab can use up
   the month's compute. Phase 5's back-off helps; paying users raise the stakes.
4. **3.8 Flash price rise on 1 Jan 2027.** Production is on 3.8 Flash today, so
   AI cost about triples next week even before freemium ships. Consider moving
   the config to flash-lite now (a config change only).
5. **Migrations run at startup.** Every phase adds one. All are additive, but
   take a Neon branch or backup before each deploy.
6. **The JWT is in `localStorage`.** Once accounts have paid value, an XSS
   hole means stolen paid access. Not in scope, but a reason to do the
   httpOnly cookie work soon.
7. **The concurrency test needs real PostgreSQL.** SQLite can't show whether a
   conditional `UPDATE ... RETURNING` is atomic under parallel requests.
8. **Under-18 users can sign up (minimum age 16)** and could reach checkout.
   Contract and refund rules for minors vary by place: Q8.
9. **Public repo.** One committed Stripe key means rotating it at once. The
   startup check refuses `sk_live_` unless `Billing__AllowLiveKeys` is set.

---

## 10. Questions for you

- **Q1. Pro limits vs cost.** Accept about $5.90 worst case, or cut to Study
  tools Pro 50 and 2 graded submissions (about $4.00)?
- **Q2. Study guides from chat.** A guide or test produced inside chat needs
  more than 800 tokens. Options:
  - (a) chat stays at 800, and guide/test requests in chat use a
    **study-tools credit** with a 6,000 cap;
  - (b) one chat credit with a 6,000 cap when a guide is requested;
  - (c) remove guide/test generation from chat.
  - Recommended: (a).
- **Q3. Model.** Switch every feature to `gemini-3.5-flash-lite` (minimal
  thinking), or keep `gemini-3.8-flash` for resume review?
- **Q4. `CompleteWithSearchAsync`** has no callers. Remove it, with
  `SearchModel`?
- **Q5. Invite links and connections.** Joining by link would let someone into
  a group without being connected to anyone in it. Allow it (the link is the
  permission), or require a connection to the person who made the link?
- **Q6. Syllabus items.**
  - Add `Assignment.Type` (assignment, exam, quiz, project, reading, other) and
    `Assignment.HasDueTime`, so date-only items aren't shown at midnight?
  - Exams currently fit only as assignments: OK?
- **Q7. Docker Desktop.** Do you have it installed? The concurrency tests use
  it. If not, they'll be skipped locally with a clear message, and you'd need
  to run them once with Docker before merging.
- **Q8. Minors.** Keep checkout open to 16–17-year-olds, or require age 18+
  for purchases?
- **Q9. Usage display for existing users.** On deploy, everyone moves from
  "5 per day" to the free monthly limits. OK to announce that in-app only?
