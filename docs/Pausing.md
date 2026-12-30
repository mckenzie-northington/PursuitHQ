# Pausing and resuming PursuitHQ

Paused on 30 December 2026. AI is off for everybody and Student Pro says
"coming soon". The planner, calendar, group chats and everything already saved
keep working. Nothing was deleted.

## The two switches

Both are environment variables on Render. Saving one restarts the API, and the
website follows by itself: no code change and no Vercel deploy.

| Setting | Paused | Running |
|---|---|---|
| `Plans__AiPaused` | not set, or `true` | `false` |
| `Billing__Enabled` | `false` | `true` |

`AiPaused` is `true` in `appsettings.json`, so AI stays off until Render says
otherwise. Note the two underscores in each name.

## To resume

1. **Vercel:** go back to Pro before taking any payment. Hobby is for
   non-commercial use only.
2. **Gemini:** check there is credit at https://aistudio.google.com/billing.
3. **Render:** set `Plans__AiPaused` to `false`. Send one AI study message and
   solve one homework problem on the live site.
4. **Before selling:** business registration, taxes, and somebody to read the
   terms. Free help: Georgia SBDC and SCORE.
5. **Stripe:** check that `STRIPE_MONTHLY_PRICE_ID` is the $9 price and
   `STRIPE_SEMESTER_PRICE_ID` the $29 one, both live and tax exclusive. Turn the
   webhook back on if it was disabled.
6. **Render:** set `Billing__Enabled` to `true`. Do one real purchase and refund,
   and check the under-18 box with a test account.

AI and payments are separate. AI can come back first, but do not sell Student
Pro while AI is paused.

## To pause again

Set `Plans__AiPaused` to `true` and `Billing__Enabled` to `false`. If anybody is
paying by then, cancel and refund them in Stripe first: switching billing off
does not stop Stripe charging a subscription.
