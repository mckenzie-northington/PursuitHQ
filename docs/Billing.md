# Billing (Stripe)

Student Pro is sold through Stripe Checkout: **$9/month** (subscription) or
**$29 once** for a 120-day Semester Pass, both plus tax. PursuitHQ never sees
a card. Billing is **off by default**; nothing here runs until you turn it on.

Production takes **real payments** (Stripe live mode) since 27 December 2026.
Local development and the tests use test mode only.

## How it fits together

- `POST /api/billing/checkout` creates a Stripe Checkout Session and returns
  its URL. The plan does **not** change here. A monthly checkout needs
  `agreedToAutoRenewal: true` (the pricing page's renewal checkbox); the time of
  consent is saved in the Stripe metadata as `autoRenewConsentUtc`. A buyer under
  18 also needs `hasGuardianPermission: true` (a checkbox only they see), saved as
  `guardianPermissionUtc`.
- Stripe calls `POST /api/stripe/webhook`. The signature is checked, the
  event's object is fetched fresh from Stripe, and the user's plan columns are
  updated. Each event is applied once.
- `/billing/success` calls `POST /api/billing/sync` with the session id, which
  asks Stripe directly, so the upgrade shows even if the webhook is slow
  (Render's free tier sleeps).
- `POST /api/billing/portal` opens Stripe's customer portal: cards, invoices,
  cancelling.
- When a subscription or pass first reaches the account, `BillingEmails` sends a
  confirmation: the price, that it renews monthly until cancelled (or that a
  pass does not renew), how to cancel and the refund policy. It is sent once,
  whether the webhook or the success page gets there first.
- Deleting an account cancels a running subscription first. If Stripe can't be
  reached, the account is not deleted.

## Legal requirements this covers

PursuitHQ sells an automatically renewing subscription, which brings it under
the federal Restore Online Shoppers' Confidence Act (ROSCA) and state automatic
renewal laws, California's (Bus. & Prof. Code 17600-17606, amended July 2025)
being the strictest. What each requirement maps to:

| Requirement | Where |
|---|---|
| Renewal terms shown clearly, next to the request for consent | The checkbox text above the Subscribe button on `/pricing` |
| Express consent to the renewal terms themselves | The checkbox, enforced by the API (`AutoRenewalConsentRequired`) |
| Record of consent | `autoRenewConsentUtc` on the Stripe subscription metadata |
| Acknowledgment the customer can keep, with terms, cancellation policy and how to cancel | The confirmation email (`BillingEmails`) |
| Cancel online, the same way they signed up | Stripe Customer Portal, from Settings → Plan & AI credits |
| Notice before a price change | Terms of Service: at least 30 days by email |
| Annual reminder for plans of a year or more | Not needed: only monthly plans and a 120-day pass are sold. Needed if a yearly plan is ever added |
| Refund policy published | `/refunds`, linked from checkout via Stripe's public details |
| Sales tax | Stripe Managed Payments |

**If you change a price,** change it in Stripe, `lib/plans.js`, the
`BillingEmails` constants, the terms, the refund policy and this file together,
and email existing subscribers at least 30 days before it applies to them.

## One-time setup in the Stripe dashboard (test mode)

Make sure the **Test mode** toggle is on for all of this. Live mode has its own
copy of every item below (product, prices, tax, portal, webhook, keys); the
production section says how it was set up.

1. **Product and prices.** Product catalog → Add product "Student Pro".
   - Price 1: $9.00, recurring, monthly. Copy its id (`price_...`).
   - Price 2: $29.00, one-off. Copy its id (`price_...`).
   - Set both prices to tax **exclusive**.
2. **Tax.** Settings → Tax: add your origin address and turn on Stripe Tax.
   Without this, checkout fails with `TaxMode` = `StripeTax`. If your account
   is eligible for Managed Payments instead, set `Billing:TaxMode` to
   `ManagedPayments`.
3. **Customer portal.** Settings → Billing → Customer portal: turn on
   cancelling subscriptions (at period end) and updating payment methods, then
   save. The portal button fails until this is saved once.
4. **API key.** Developers → API keys: the **secret** test key (`sk_test_...`).

## Running it locally

Secrets go in user-secrets, in
`C:\Users\mcken\Desktop\Personal Projects\PursuitHQ\Backend\PursuitHQ\PursuitHQ.API`.
Each command asks nothing back and prints nothing secret:

```powershell
dotnet user-secrets set STRIPE_SECRET_KEY "sk_test_..."
dotnet user-secrets set STRIPE_MONTHLY_PRICE_ID "price_..."
dotnet user-secrets set STRIPE_SEMESTER_PRICE_ID "price_..."
dotnet user-secrets set Billing:Enabled true
```

The webhook secret comes from the Stripe CLI, which forwards test events to
your machine:

```powershell
stripe login
stripe listen --events checkout.session.completed,checkout.session.async_payment_succeeded,customer.subscription.created,customer.subscription.updated,customer.subscription.deleted,customer.subscription.paused,customer.subscription.resumed,invoice.paid,invoice.payment_failed,charge.refunded --forward-to http://localhost:5051/api/stripe/webhook
```

`stripe listen` prints a `whsec_...` secret once at the start. Save it:

```powershell
dotnet user-secrets set STRIPE_WEBHOOK_SECRET "whsec_..."
```

Then restart the API and keep `stripe listen` running while testing.

Test cards: `4242 4242 4242 4242` (works), `4000 0000 0000 0341` (attaches, then
fails at the first renewal), any future date, any CVC, any postcode.

## Production (Render), live

**Paused since December 2026** (`Billing__Enabled=false`). See `Pausing.md`.

Production runs on the live Stripe account. Everything was created again in
live mode, because test and live share no ids:

- Product "Student Pro" with a monthly price and a one-off price, both tax
  exclusive, tax code "Software as a service (SaaS) - personal use". The owner
  changed them from $7 and $25 to $9 and $29 on 28 December 2026. End any
  subscription on an old price: the app ignores events for other prices
- Managed Payments for sales tax (`Billing__TaxMode=ManagedPayments`)
- Customer portal saved, with cancelling at period end, card updates and
  invoice history
- Branding (icon, logo, `#10804f`) and public details (support@pursuit-hq.com,
  statement descriptor PURSUITHQ)

Render holds the live `STRIPE_SECRET_KEY` (`sk_live_...`),
`STRIPE_WEBHOOK_SECRET`, `STRIPE_MONTHLY_PRICE_ID`, `STRIPE_SEMESTER_PRICE_ID`,
plus `Billing__Enabled=true` and `Billing__AllowLiveKeys=true`. The live webhook
endpoint is `https://api.pursuit-hq.com/api/stripe/webhook` with these events:

- `checkout.session.completed`, `checkout.session.async_payment_succeeded`
- `customer.subscription.created`, `.updated`, `.deleted`, `.paused`, `.resumed`
- `invoice.paid`, `invoice.payment_failed`
- `charge.refunded`

A live key (`sk_live_...`) stops the API at startup unless
`Billing__AllowLiveKeys=true` is also set. Never set it on a local machine or a
test environment. A real $25 purchase and refund were tested after the switch:
the plan, the receipt, the webhook and the refund all worked.

If a deploy fails at startup after a settings change, open that deploy's log on
Render: it names the setting that is missing or wrong.

If billing is on and a setting is missing or malformed, the API refuses to
start and names the setting (never its value).

## Refunds

The policy students see is `/refunds` (`app/refunds/page.js`), summarised in
the terms (section "Paid plans, cancelling and refunds"):

- cancel any time; a monthly plan runs to the end of the paid month;
- full refund within 7 days of a person's first purchase;
- billing mistakes refunded whenever they happened;
- everything else by email to the support address (`lib/support.js`).

In the Stripe dashboard, Settings → Public details: set the support email and
the support, terms and refund policy URLs, so Stripe's receipts and checkout
point at them.

Refunds are done in the Stripe dashboard (Payments → the payment → Refund).

- A **Semester Pass** refunded **in full** ends by itself: the `charge.refunded`
  webhook takes back exactly the days that purchase added. If the student had
  bought a second pass on top, that one's days stay. A partial refund (a
  goodwill amount) leaves the pass alone.
- A **monthly** payment refunded **in full** cancels the subscription straight
  away, if it was the payment for the current month (the subscription's
  latest invoice). Pro ends and nothing renews. Refunding an **older** month,
  or only part of a payment, leaves the subscription running.
