# PursuitHQ

An all-in-one platform that empowers college students to manage coursework, study
materials, career documents, and the classmates they work with.

## What it does

PursuitHQ helps students:

- Track courses, class meeting times, and assignments
- See everything on one calendar — classes, due dates, events, reminders
- Keep study materials per course in nested folders, with typed notes and search
- Turn those materials into flashcards, practice tests, and study guides with AI,
  and ask a per-course tutor questions about them
- Build or import a resume, get AI review on it, and score it against a job posting
- Find classmates, connect with them, and message them one to one or in groups
- Get email reminders for deadlines, plus daily and weekly digests
- Import assignments straight from a syllabus with AI
- Use PursuitHQ free, or upgrade to **Student Pro** for far more AI: $9 a month
  or a $29 Semester Pass (120 days, no renewal), paid through Stripe
- (Planned) Track career goals, skills, and certifications, and see analytics

The internship tracker and job search were built and then removed in September
2026 — see `docs/Roadmap.md` §5. The resume-to-posting matcher and saved jobs
survived and still work.

## Tech stack

**Backend:** C#, ASP.NET Core Web API (.NET 10 LTS), Entity Framework Core, ASP.NET Core Identity + JWT, PostgreSQL

**Frontend:** Next.js 16 (App Router), React 19, JavaScript, Tailwind CSS 4

**Database:** PostgreSQL, pgAdmin

**Email:** Resend, with a console fallback so the whole flow runs locally

**AI:** Google Gemini, behind an `IAiService` interface

**Payments:** Stripe Checkout, Customer Portal and webhooks (Stripe.net). Sales
tax through Stripe Managed Payments. PursuitHQ never sees a card.

**Files:** Cloudflare R2 in production, local disk in development

**Hosting:** API on Render (Docker), website on Vercel, database on Neon

**Tests:** xUnit, `Backend/PursuitHQ/PursuitHQ.Tests`, on an in-memory SQLite database

## Project structure

```
PursuitHQ
├── Backend/PursuitHQ/PursuitHQ.API   # ASP.NET Core Web API (PursuitHQ.slnx alongside it)
├── Backend/PursuitHQ/PursuitHQ.Tests # xUnit tests
├── Frontend/pursuithq-web            # Next.js app
├── docs                              # Requirements, features, database, API, architecture,
│                                     #   security, deployment, roadmap
├── start-dev.ps1                     # Starts the API and the website together (Windows)
└── README.md
```

## Getting started (backend)

The API reads its secrets from .NET user-secrets, so nothing sensitive is in the
repo. From `Backend/PursuitHQ/PursuitHQ.API`:

```
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Database=pursuithq;Username=postgres;Password=<yours>"
dotnet user-secrets set "Jwt:Key" "<32+ character random string>"
dotnet restore
dotnet ef database update
dotnet run
```

`Jwt:Key` is required — the API refuses to start without it. `Ai:ApiKey` and
`Email:ApiKey` are optional: without them the AI features report themselves as
unconfigured and emails print to the terminal instead of sending. Billing is off
until `Billing:Enabled` is true; `docs/Billing.md` has the Stripe settings.

Migrations run automatically when the API starts.

`dotnet run` listens on `http://localhost:5051`. The API docs are at
`http://localhost:5051/swagger` (Development only). The root URL has no page and
returns 404, which is normal for an API.

## Getting started (frontend)

```
cd Frontend/pursuithq-web
npm install
npm run dev
```

Then visit `http://localhost:3000`. No env file is needed locally — the frontend
falls back to `http://localhost:5051` when `NEXT_PUBLIC_API_URL` is not set.

Both have to be running. The website is a face on top of the API.

On Windows, `.\start-dev.ps1` from the repo root starts both and opens the browser.

## Documentation

`docs/README.md` is the index. Start with `docs/START-HERE.md` for how to run
everything and what is built; `docs/Roadmap.md` for what is next.

`docs/Billing.md` covers payments, `docs/Freemium.md` the plans and AI limits.
The public policies are in the website itself: `/terms`, `/privacy` and `/refunds`.

## Tests

From `Backend/PursuitHQ`:

```
dotnet test PursuitHQ.Tests
```

The tests cover conversation isolation between users, email verification,
plan entitlements and AI limits, the Stripe webhook and checkout (signatures,
refunds, renewal consent, purchase confirmations), the age check, syllabus import
and profile photo decoding. If Windows Smart App Control blocks the freshly built
test DLL, run them in the .NET SDK container instead:

```
docker run --rm -v "${PWD}:/src" -w /src mcr.microsoft.com/dotnet/sdk:10.0 dotnet test PursuitHQ.Tests
```
